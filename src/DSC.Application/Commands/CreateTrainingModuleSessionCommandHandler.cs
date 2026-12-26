using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public record class CreateTrainingModuleSessionCommand(
    long TrainingModuleId,
    WriteTrainingModuleSessionDto Body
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

        var module =
            await moduleRepository.GetByIdAsync(command.TrainingModuleId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"No se encontró ningún módulo de capacitación con el id '{command.TrainingModuleId}'."
            );

        var blocks = command.Body.Schedules;
        var schedules = ValidateSchedules(blocks, nowUtc);
        var facilities = await TrainingModuleSessionWriter.LoadFacilitiesAsync(
            sessionRepository,
            schedules,
            cancellationToken
        );
        var places = ProgrammingPlaces.Resolve(
            schedules,
            facilities,
            currentIds: new HashSet<long>()
        );

        var capacity = command.Body.HasCapacity ? command.Body.Capacity : places.CapacityLimit;
        if (capacity is < 0)
            throw new RequestValidationException("El cupo no puede ser negativo.");
        places.EnsureFits(capacity);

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
            CreatedAt = nowUtc.UtcDateTime,
        };

        session.StatusHistories.Add(
            new TrainingModuleSessionStatusHistory
            {
                StatusId = status.Id,
                ChangedByUserId = currentUser?.Id,
                ChangedAt = nowUtc.UtcDateTime,
            }
        );

        var instructors = await TrainingModuleSessionWriter.ResolveInstructorsAsync(
            sessionRepository,
            blocks,
            command.Body.Instructor,
            cancellationToken
        );
        foreach (var (details, instructor) in schedules.Zip(instructors))
            session.AddSchedule(details, instructor, nowUtc);

        await sessionRepository.AddSessionAsync(session, cancellationToken);

        var created =
            await sessionRepository.GetByIdForCalendarAsync(session.Id, cancellationToken)
            ?? throw new InvalidOperationException(
                "La programación se creó pero no se pudo recargar."
            );

        return CalendarSessionMapping.ToDto(created, currentPersonId: null, nowUtc);
    }

    private static List<ScheduleDetails> ValidateSchedules(
        IReadOnlyList<WriteTrainingModuleScheduleDto>? blocks,
        DateTimeOffset utcNow
    )
    {
        if (blocks is null || blocks.Count == 0)
            throw new RequestValidationException("La programación debe tener al menos una sesión.");

        var schedules = blocks.Select(TrainingModuleSessionWriter.ToDetails).ToList();
        foreach (var details in schedules)
        {
            details.EnsureValid();
            details.EnsureStartsFrom(utcNow);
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
