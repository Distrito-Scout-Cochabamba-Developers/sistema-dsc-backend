using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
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

        foreach (var block in schedules)
        {
            session.Schedules.Add(
                new TrainingModuleSchedule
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
                }
            );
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
