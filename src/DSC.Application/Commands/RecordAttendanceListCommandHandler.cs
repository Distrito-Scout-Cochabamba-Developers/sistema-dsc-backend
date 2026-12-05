using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>Anota, una sola vez, la lista de asistencia de una sesión.</summary>
public class RecordAttendanceListCommandHandler(
    IAttendanceListRepository repository,
    ICurrentUser currentUser,
    TimeProvider clock,
    IUnitOfWork unitOfWork
)
{
    public async Task<AttendanceListDto> HandleAsync(
        long scheduleId,
        RecordAttendanceListDto? request,
        CancellationToken cancellationToken = default
    )
    {
        var initial =
            await repository.FindScheduleForAccessAsync(scheduleId, cancellationToken)
            ?? throw new KeyNotFoundException("No se encontró la sesión.");
        if (!AttendanceListAccess.CanRecord(currentUser, initial))
            throw new ResourceAccessDeniedException();
        return await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                await repository.LockProgrammingForScheduleAsync(scheduleId, token);
                var schedule = await AttendanceSchedule.FindAuthorizedAsync(
                    scheduleId,
                    repository,
                    currentUser,
                    cancellationToken
                );
                var userId = currentUser.Id ?? throw new ResourceAccessDeniedException();
                if (await repository.FindByScheduleAsync(scheduleId, cancellationToken) is not null)
                    throw new AttendanceAlreadyRecordedException();

                var list = AttendanceList.Record(
                    schedule,
                    ReadPresence(request),
                    userId,
                    clock.GetUtcNow().UtcDateTime,
                    clock.GetBoliviaToday()
                );
                repository.Add(list);
                await repository.SaveAndRecalculateAsync(
                    schedule.TrainingModuleSessionId,
                    clock.GetUtcNow().UtcDateTime,
                    cancellationToken
                );

                var recorded = await repository.FindByScheduleAsync(scheduleId, cancellationToken);
                return AttendanceSchedule.ToDto(schedule, recorded, currentUser, clock);
            },
            cancellationToken
        );
    }

    private static List<(long EnrollmentId, bool Present)> ReadPresence(
        RecordAttendanceListDto? request
    )
    {
        if (request?.Entries is not { } entries)
            throw new InvalidAttendanceEntriesException("La lista de asistencia es obligatoria.");
        return entries
            .Select(entry =>
                entry is { EnrollmentId: { } enrollmentId, Present: { } present }
                    ? (enrollmentId, present)
                    : throw new InvalidAttendanceEntriesException(
                        "Cada entrada necesita la inscripción y si estuvo presente."
                    )
            )
            .ToList();
    }
}
