using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public record class CreateTrainingModuleSessionCommand(
    long TrainingModuleId,
    WriteTrainingModuleSessionDto Body,
    bool CanExpandCapacity = false,
    long? ChangedByUserId = null
);

public class CreateTrainingModuleSessionCommandHandler(
    ITrainingModuleRepository moduleRepository,
    ITrainingModuleSessionRepository sessionRepository,
    TimeProvider? timeProvider = null,
    ICurrentUser? currentUser = null
)
{
    public async Task<CalendarSessionDto> HandleAsync(
        CreateTrainingModuleSessionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        var clock = timeProvider ?? TimeProvider.System;
        var nowUtc = clock.GetUtcNow();
        var nowBolivia = nowUtc.ToOffset(CalendarSessionMapping.BoliviaOffset);

        var module =
            await moduleRepository.GetByIdAsync(command.TrainingModuleId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"No se encontró ningún módulo de capacitación con el id '{command.TrainingModuleId}'."
            );

        var schedules = NormalizeSchedules(command.Body.Schedules, nowBolivia);
        var facilities = new Dictionary<long, Facility>();
        foreach (var id in schedules.Select(block => block.FacilityId).OfType<long>().Distinct())
        {
            facilities[id] =
                await sessionRepository.GetFacilityByIdAsync(id, cancellationToken)
                ?? throw new KeyNotFoundException($"No se encontró la sede con el id '{id}'.");
        }

        var firstFacility = schedules
            .Where(block => block.FacilityId.HasValue)
            .OrderBy(block => block.PartNumber)
            .ThenBy(block => block.SessionDate)
            .ThenBy(block => block.StartTime)
            .FirstOrDefault();
        int? defaultCapacity =
            firstFacility is not null
            && facilities[firstFacility.FacilityId!.Value].Capacity is short facilityCapacity
                ? Math.Max(0, (int)facilityCapacity)
                : null;
        var capacity = command.Body.HasCapacity ? command.Body.Capacity : defaultCapacity;
        if (capacity is < 0)
            throw new RequestValidationException("El cupo no puede ser negativo.");

        if (
            command.Body.HasCapacity
            && !command.CanExpandCapacity
            && defaultCapacity is not null
            && (capacity is null || capacity > defaultCapacity)
        )
            throw new CapacityPermissionException();

        var statusCode = string.IsNullOrWhiteSpace(command.Body.StatusCode)
            ? CalendarSessionMapping.DefaultSessionStatusCode
            : command.Body.StatusCode.Trim();

        var status = await sessionRepository.GetOrCreateStatusByCodeAsync(
            statusCode,
            StatusDisplayName(statusCode),
            cancellationToken
        );

        var session = new TrainingModuleSession
        {
            TrainingModuleId = module.Id,
            TrainingModuleSessionStatusId = status.Id,
            IsRegistrationOpen = command.Body.IsRegistrationOpen ?? true,
            Capacity = capacity,
            QrToken = Guid.NewGuid(),
            CreatedAt = nowUtc.UtcDateTime,
        };

        session.StatusHistories.Add(
            new TrainingModuleSessionStatusHistory
            {
                StatusId = status.Id,
                ChangedByUserId = command.ChangedByUserId ?? currentUser?.Id,
                ChangedAt = nowUtc.UtcDateTime,
            }
        );

        var validatedUsersByKey = new Dictionary<(long? UserId, long? PersonId), User>();

        foreach (var block in schedules)
        {
            var schedule = new TrainingModuleSchedule
            {
                SessionDate = block.SessionDate,
                StartTime = block.StartTime,
                EndTime = block.EndTime,
                FacilityId = block.FacilityId,
                CustomLocation = string.IsNullOrWhiteSpace(block.CustomLocation)
                    ? null
                    : block.CustomLocation.Trim(),
                PartNumber = block.PartNumber,
                PartTitle = string.IsNullOrWhiteSpace(block.PartTitle)
                    ? null
                    : block.PartTitle.Trim(),
            };
            session.Schedules.Add(schedule);

            var instructorDto = block.Instructor ?? command.Body.Instructor;
            if (instructorDto is not null)
            {
                var instructor = await BuildInstructorAsync(
                    instructorDto,
                    schedule,
                    nowUtc.UtcDateTime,
                    validatedUsersByKey,
                    cancellationToken
                );
                session.Instructors.Add(instructor);
            }
        }

        await sessionRepository.AddSessionAsync(session, cancellationToken);

        var created =
            await sessionRepository.GetByIdForCalendarAsync(session.Id, cancellationToken)
            ?? throw new InvalidOperationException(
                "La programación se creó pero no se pudo recargar."
            );

        return CalendarSessionMapping.ToDto(created, currentPersonId: null);
    }

    private static IReadOnlyList<WriteTrainingModuleScheduleDto> NormalizeSchedules(
        IReadOnlyList<WriteTrainingModuleScheduleDto>? schedules,
        DateTimeOffset nowBolivia
    )
    {
        if (schedules is null || schedules.Count == 0)
            throw new RequestValidationException(
                "La programación debe tener al menos un bloque de horario."
            );

        foreach (var block in schedules)
        {
            if (block.EndTime <= block.StartTime)
                throw new RequestValidationException(
                    "La hora de fin debe ser posterior a la hora de inicio."
                );

            var startsAt = CalendarSessionMapping.At(block.SessionDate, block.StartTime);
            if (startsAt < nowBolivia)
                throw new RequestValidationException(
                    "No se puede programar una sesión en una fecha u hora pasada."
                );

            if (
                !string.IsNullOrWhiteSpace(block.CustomLocation)
                && block.CustomLocation.Trim().Length > 200
            )
                throw new RequestValidationException(
                    "La ubicación o enlace no puede superar los 200 caracteres."
                );
        }

        return schedules;
    }

    private async Task<TrainingModuleInstructor> BuildInstructorAsync(
        WriteTrainingModuleInstructorDto dto,
        TrainingModuleSchedule schedule,
        DateTime nowUtc,
        IDictionary<(long? UserId, long? PersonId), User> cache,
        CancellationToken cancellationToken
    )
    {
        var type = ParseInstructorType(dto.Type);
        if (type == InstructorType.Internal)
        {
            if (
                !string.IsNullOrWhiteSpace(dto.ExternalName)
                || !string.IsNullOrWhiteSpace(dto.ExternalPhone)
                || !string.IsNullOrWhiteSpace(dto.ExternalInstitution)
            )
            {
                throw new RequestValidationException(
                    "Un disertante interno no debe incluir datos de disertante externo."
                );
            }

            if (!dto.UserId.HasValue && !dto.PersonId.HasValue)
            {
                throw new RequestValidationException(
                    "Debes seleccionar un dirigente con cuenta activa como disertante interno."
                );
            }

            var cacheKey = (dto.UserId, dto.PersonId);
            if (!cache.TryGetValue(cacheKey, out var user))
            {
                var loaded = await sessionRepository.GetInstructorCandidateUserAsync(
                    dto.UserId,
                    dto.PersonId,
                    cancellationToken
                );

                if (
                    loaded is null
                    || loaded.Person is null
                    || !string.Equals(
                        loaded.UserStatus?.Code,
                        "ACTIVE",
                        StringComparison.OrdinalIgnoreCase
                    )
                    || string.Equals(
                        loaded.Person.FormationCondition,
                        "ROVER",
                        StringComparison.OrdinalIgnoreCase
                    )
                    || (dto.UserId.HasValue && loaded.Id != dto.UserId.Value)
                    || (dto.PersonId.HasValue && loaded.PersonId != dto.PersonId.Value)
                )
                {
                    throw new RequestValidationException(
                        "El disertante interno seleccionado no existe o no tiene una cuenta activa."
                    );
                }

                cache[cacheKey] = loaded;
                user = loaded;
            }

            return new TrainingModuleInstructor
            {
                Schedule = schedule,
                InstructorType = InstructorType.Internal,
                PersonId = user.PersonId,
                UserId = user.Id,
                InvitedAt = nowUtc,
            };
        }

        if (dto.UserId.HasValue || dto.PersonId.HasValue)
        {
            throw new RequestValidationException(
                "Un disertante externo no debe vincularse a una cuenta de usuario ni persona."
            );
        }

        var externalName = dto.ExternalName?.Trim();
        var externalPhone = dto.ExternalPhone?.Trim();
        var externalInstitution = string.IsNullOrWhiteSpace(dto.ExternalInstitution)
            ? null
            : dto.ExternalInstitution.Trim();

        if (string.IsNullOrWhiteSpace(externalName))
            throw new RequestValidationException("El nombre del disertante externo es obligatorio.");

        if (externalName.Length > 150)
            throw new RequestValidationException(
                "El nombre del disertante externo no puede superar 150 caracteres."
            );

        if (string.IsNullOrWhiteSpace(externalPhone))
            throw new RequestValidationException(
                "El teléfono del disertante externo es obligatorio."
            );

        if (externalPhone.Length > 40)
            throw new RequestValidationException(
                "El teléfono del disertante externo no puede superar 40 caracteres."
            );

        if (externalInstitution is { Length: > 150 })
            throw new RequestValidationException(
                "La institución del disertante externo no puede superar 150 caracteres."
            );

        return new TrainingModuleInstructor
        {
            Schedule = schedule,
            InstructorType = InstructorType.External,
            ExternalName = externalName,
            ExternalPhone = externalPhone,
            ExternalInstitution = externalInstitution,
            InvitedAt = nowUtc,
        };
    }

    private static InstructorType ParseInstructorType(string? rawType)
    {
        if (string.Equals(rawType?.Trim(), "INTERNAL", StringComparison.OrdinalIgnoreCase))
            return InstructorType.Internal;

        if (string.Equals(rawType?.Trim(), "EXTERNAL", StringComparison.OrdinalIgnoreCase))
            return InstructorType.External;

        throw new RequestValidationException(
            "El tipo de disertante debe ser INTERNAL o EXTERNAL."
        );
    }

    private static string StatusDisplayName(string code) =>
        code.ToUpperInvariant() switch
        {
            "PLANNED" => "Planificada",
            "OPEN" => "Inscripción abierta",
            "IN_PROGRESS" => "En curso",
            "CLOSED" => "Cerrada",
            "CANCELLED" => "Cancelada",
            _ => code,
        };
}
