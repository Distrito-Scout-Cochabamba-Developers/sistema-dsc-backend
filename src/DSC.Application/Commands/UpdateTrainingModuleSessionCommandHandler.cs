using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public record class UpdateTrainingModuleSessionCommand(
    long SessionId,
    WriteTrainingModuleSessionDto Body
);

public class UpdateTrainingModuleSessionCommandHandler(
    ITrainingModuleSessionRepository sessionRepository,
    TimeProvider? timeProvider = null,
    IUnitOfWork? unitOfWork = null
)
{
    public async Task<AdminModuleSessionDto> HandleAsync(
        UpdateTrainingModuleSessionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        if (unitOfWork is not null)
            return await unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    await sessionRepository.LockProgrammingAsync(command.SessionId, token);
                    return await UpdateAsync(command, token);
                },
                cancellationToken
            );
        return await UpdateAsync(command, cancellationToken);
    }

    private async Task<AdminModuleSessionDto> UpdateAsync(
        UpdateTrainingModuleSessionCommand command,
        CancellationToken cancellationToken
    )
    {
        var clock = timeProvider ?? TimeProvider.System;
        var nowUtc = clock.GetUtcNow();
        var nowBolivia = nowUtc.ToOffset(TrainingModuleSession.BoliviaOffset);

        var session =
            await sessionRepository.GetByIdForEditAsync(command.SessionId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"No se encontró ninguna programación con el id '{command.SessionId}'."
            );

        session.EnsureCanEdit(nowUtc);

        var incomingSchedules = command.Body.Schedules;
        if (incomingSchedules is null || incomingSchedules.Count == 0)
            throw new RequestValidationException("La programación debe tener al menos una sesión.");

        var existingById = session.Schedules.ToDictionary(item => item.Id);
        var matchedSchedules =
            new List<(WriteTrainingModuleScheduleDto Dto, TrainingModuleSchedule? Existing)>();
        var claimedIds = new HashSet<long>();

        foreach (var block in incomingSchedules)
        {
            TrainingModuleSessionWriter.ValidateBlockBasics(block);

            TrainingModuleSchedule? existing = null;
            if (block.Id.HasValue)
            {
                if (!existingById.TryGetValue(block.Id.Value, out existing))
                    throw new RequestValidationException(
                        $"La sesión '{block.Id.Value}' no pertenece a la programación."
                    );

                if (existing.IsCancelled)
                    throw new InvalidOperationException(
                        "No se puede modificar una sesión cancelada."
                    );

                if (!claimedIds.Add(existing.Id))
                    throw new RequestValidationException(
                        "Las sesiones no pueden repetir el mismo identificador."
                    );
            }
            else
            {
                existing = session.Schedules.FirstOrDefault(item =>
                    !item.IsCancelled
                    && !claimedIds.Contains(item.Id)
                    && item.PartNumber == block.PartNumber
                    && item.SessionDate == block.SessionDate
                    && item.StartTime == block.StartTime
                    && item.EndTime == block.EndTime
                );
                if (existing is not null)
                    claimedIds.Add(existing.Id);
            }

            var timingUnchanged =
                existing is not null
                && existing.SessionDate == block.SessionDate
                && existing.StartTime == block.StartTime
                && existing.EndTime == block.EndTime;

            if (!timingUnchanged)
            {
                var startsAt = CalendarSessionMapping.At(block.SessionDate, block.StartTime);
                if (startsAt < nowBolivia)
                    throw new RequestValidationException(
                        "No se puede programar una sesión en una fecha u hora pasada."
                    );
            }

            matchedSchedules.Add((block, existing));
        }

        var resultingEndsAt = incomingSchedules.Max(block =>
            CalendarSessionMapping.At(block.SessionDate, block.EndTime)
        );
        if (resultingEndsAt <= nowBolivia)
            throw new RequestValidationException(
                "La última sesión debe finalizar en una fecha y hora posterior a la actual."
            );

        var currentFacilityIds = session
            .Schedules.Where(item => !item.IsCancelled)
            .Select(item => item.FacilityId)
            .OfType<long>()
            .ToHashSet();
        var facilities = await TrainingModuleSessionWriter.LoadFacilitiesAsync(
            sessionRepository,
            incomingSchedules,
            currentFacilityIds,
            cancellationToken
        );

        // Reducir la capacidad de un lugar no invalida lo ya programado: solo se exige al cambiar cupo o lugar.
        var resultingCapacity = command.Body.HasCapacity ? command.Body.Capacity : session.Capacity;
        if (resultingCapacity != session.Capacity || !currentFacilityIds.SetEquals(facilities.Keys))
            TrainingModuleSessionWriter.EnsureCapacityFits(
                TrainingModuleSessionWriter.GetCapacityLimit(facilities),
                resultingCapacity
            );

        var validatedUsersByKey = new Dictionary<(long? UserId, long? PersonId), User>();
        var syncSpecs = new List<TrainingModuleSession.ScheduleSyncSpec>(matchedSchedules.Count);
        foreach (var (block, existing) in matchedSchedules)
        {
            var instructor = await TrainingModuleSessionWriter.ResolveScheduleInstructorAsync(
                sessionRepository,
                block,
                command.Body.Instructor,
                validatedUsersByKey,
                cancellationToken
            );
            syncSpecs.Add(TrainingModuleSessionWriter.ToSpec(block, existing, instructor));
        }

        var changesScheduleStructure =
            matchedSchedules.Count != session.Schedules.Count(item => !item.IsCancelled)
            || matchedSchedules.Any(item =>
                item.Existing is null
                || item.Existing.SessionDate != item.Dto.SessionDate
                || item.Existing.StartTime != item.Dto.StartTime
                || item.Existing.EndTime != item.Dto.EndTime
            );
        if (
            changesScheduleStructure
            && await sessionRepository.HasRecordedAttendanceAsync(session.Id, cancellationToken)
        )
            throw new InvalidOperationException(
                "No se pueden agregar, quitar ni cambiar fechas u horarios de sesiones con asistencia anotada."
            );

        var previousInstructorIds = session
            .Schedules.Where(item => !item.IsCancelled)
            .Select(item => item.Instructor?.PersonId)
            .OfType<long>()
            .ToHashSet();

        session.UpdateDetails(
            command.Body.HasCapacity,
            command.Body.Capacity,
            command.Body.IsRegistrationOpen
        );
        var removals = session.SyncSchedules(syncSpecs, nowUtc);
        foreach (var instructor in removals.RemovedInstructors)
            sessionRepository.RemoveInstructor(instructor);
        foreach (var schedule in removals.RemovedSchedules)
            sessionRepository.RemoveSchedule(schedule);

        var released = session.GetEnrollmentsOfInstructors(previousInstructorIds);

        await sessionRepository.SaveChangesAsync(cancellationToken);
        if (released.Count > 0)
            await sessionRepository.RemoveEnrollmentsAsync(
                [.. released.Select(item => item.Id)],
                cancellationToken
            );

        var reloaded =
            await sessionRepository.GetByIdForCalendarAsync(session.Id, cancellationToken)
            ?? throw new InvalidOperationException(
                "La programación se actualizó pero no se pudo recargar."
            );

        var releasedPersonIds = released.Select(item => item.PersonId).ToHashSet();
        return AdminSessionMapping.ToDto(reloaded, nowUtc) with
        {
            CancelledEnrollments =
            [
                .. reloaded
                    .Schedules.Select(item => item.Instructor?.Person)
                    .OfType<Person>()
                    .Where(person => releasedPersonIds.Contains(person.Id))
                    .Select(person => person.FullName)
                    .Distinct(),
            ],
        };
    }
}
