using DSC.Application.DTOs;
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
    TimeProvider? timeProvider = null
)
{
    public async Task<AdminModuleSessionDto> HandleAsync(
        UpdateTrainingModuleSessionCommand command,
        CancellationToken cancellationToken = default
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
            throw new RequestValidationException(
                "La programación debe tener al menos un bloque de horario."
            );

        var existingById = session.Schedules.ToDictionary(item => item.Id);
        var matchedSchedules = new List<(WriteTrainingModuleScheduleDto Dto, TrainingModuleSchedule? Existing)>();
        var claimedIds = new HashSet<long>();

        foreach (var block in incomingSchedules)
        {
            TrainingModuleSessionWriter.ValidateBlockBasics(block);

            TrainingModuleSchedule? existing = null;
            if (block.Id.HasValue)
            {
                if (!existingById.TryGetValue(block.Id.Value, out existing))
                    throw new RequestValidationException(
                        $"El bloque de horario '{block.Id.Value}' no pertenece a la programación."
                    );

                if (!claimedIds.Add(existing.Id))
                    throw new RequestValidationException(
                        "Los bloques de horario no pueden repetir el mismo identificador."
                    );
            }
            else
            {
                existing = session.Schedules.FirstOrDefault(item =>
                    !claimedIds.Contains(item.Id)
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

        if (command.Body.HasCapacity)
        {
            var nextCapacity = command.Body.Capacity;
            if (nextCapacity is < 0)
                throw new RequestValidationException("El cupo no puede ser negativo.");

            if (nextCapacity is int cap && cap < session.Enrollments.Count)
                throw new InvalidOperationException(
                    $"El cupo ({cap}) no puede ser menor a la cantidad actual de inscritos ({session.Enrollments.Count})."
                );
        }

        _ = await TrainingModuleSessionWriter.LoadFacilitiesAsync(
            sessionRepository,
            incomingSchedules,
            cancellationToken
        );

        var validatedUsersByKey = new Dictionary<(long? UserId, long? PersonId), User>();
        var resolvedInstructors = new List<TrainingModuleSessionWriter.ResolvedInstructorSpec?>(
            matchedSchedules.Count
        );
        foreach (var (block, _) in matchedSchedules)
        {
            var instructorDto = block.Instructor ?? command.Body.Instructor;
            if (instructorDto is null)
            {
                resolvedInstructors.Add(null);
                continue;
            }

            resolvedInstructors.Add(
                await TrainingModuleSessionWriter.ResolveInstructorAsync(
                    sessionRepository,
                    instructorDto,
                    validatedUsersByKey,
                    cancellationToken
                )
            );
        }

        if (command.Body.HasCapacity)
            session.Capacity = command.Body.Capacity;

        if (command.Body.IsRegistrationOpen.HasValue)
            session.IsRegistrationOpen = command.Body.IsRegistrationOpen.Value;

        var survivingIds = matchedSchedules
            .Where(item => item.Existing is not null)
            .Select(item => item.Existing!.Id)
            .ToHashSet();

        // Quitar primero instructores ligados a bloques eliminados para respetar DeleteBehavior.Restrict.
        foreach (var oldSchedule in session.Schedules.Where(s => !survivingIds.Contains(s.Id)).ToArray())
        {
            var boundInstructors = session
                .Instructors.Where(i => i.TrainingModuleScheduleId == oldSchedule.Id)
                .ToArray();
            foreach (var instructor in boundInstructors)
            {
                if (instructor.Evaluations.Count > 0)
                {
                    instructor.TrainingModuleScheduleId = null;
                }
                else
                {
                    session.Instructors.Remove(instructor);
                    sessionRepository.RemoveInstructor(instructor);
                }
            }

            session.Schedules.Remove(oldSchedule);
            sessionRepository.RemoveSchedule(oldSchedule);
        }

        for (var i = 0; i < matchedSchedules.Count; i++)
        {
            var (block, existing) = matchedSchedules[i];
            var instructorSpec = resolvedInstructors[i];

            TrainingModuleSchedule schedule;
            if (existing is not null)
            {
                existing.SessionDate = block.SessionDate;
                existing.StartTime = block.StartTime;
                existing.EndTime = block.EndTime;
                existing.FacilityId = block.FacilityId;
                existing.CustomLocation = TrainingModuleSessionWriter.NormalizeOptionalText(
                    block.CustomLocation
                );
                existing.PartNumber = block.PartNumber;
                existing.PartTitle = TrainingModuleSessionWriter.NormalizeOptionalText(
                    block.PartTitle
                );
                schedule = existing;
            }
            else
            {
                schedule = new TrainingModuleSchedule
                {
                    TrainingModuleSessionId = session.Id,
                    SessionDate = block.SessionDate,
                    StartTime = block.StartTime,
                    EndTime = block.EndTime,
                    FacilityId = block.FacilityId,
                    CustomLocation = TrainingModuleSessionWriter.NormalizeOptionalText(
                        block.CustomLocation
                    ),
                    PartNumber = block.PartNumber,
                    PartTitle = TrainingModuleSessionWriter.NormalizeOptionalText(block.PartTitle),
                };
                session.Schedules.Add(schedule);
            }

            var existingInstructor = session.Instructors.FirstOrDefault(item =>
                item.TrainingModuleScheduleId == schedule.Id && schedule.Id > 0
            );

            if (instructorSpec is not null)
            {
                if (existingInstructor is not null)
                {
                    TrainingModuleSessionWriter.ApplyToEntity(existingInstructor, instructorSpec);
                }
                else
                {
                    var createdInstructor = new TrainingModuleInstructor
                    {
                        TrainingModuleSessionId = session.Id,
                        Schedule = schedule,
                        InvitedAt = nowUtc.UtcDateTime,
                    };
                    TrainingModuleSessionWriter.ApplyToEntity(createdInstructor, instructorSpec);
                    session.Instructors.Add(createdInstructor);
                }
            }
            else if (existingInstructor is not null)
            {
                if (existingInstructor.Evaluations.Count > 0)
                    throw new InvalidOperationException(
                        "No se puede quitar un disertante que ya tiene evaluaciones registradas."
                    );

                session.Instructors.Remove(existingInstructor);
                sessionRepository.RemoveInstructor(existingInstructor);
            }
        }

        // Limpiar instructores heredados sin bloque si ahora cada bloque define el suyo.
        if (resolvedInstructors.Any(spec => spec is not null))
        {
            foreach (
                var legacy in session
                    .Instructors.Where(item =>
                        item.Id > 0
                        && item.TrainingModuleScheduleId is null
                        && item.Evaluations.Count == 0
                    )
                    .ToArray()
            )
            {
                session.Instructors.Remove(legacy);
                sessionRepository.RemoveInstructor(legacy);
            }
        }

        await sessionRepository.SaveChangesAsync(cancellationToken);

        var reloaded =
            await sessionRepository.GetByIdForCalendarAsync(session.Id, cancellationToken)
            ?? throw new InvalidOperationException(
                "La programación se actualizó pero no se pudo recargar."
            );

        return AdminSessionMapping.ToDto(reloaded, nowUtc);
    }
}
