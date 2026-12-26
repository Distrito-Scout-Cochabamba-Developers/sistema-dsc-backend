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
    ModuleApprovalRecalculator approvals,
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
                    token
                );
                var userId = currentUser.Id ?? throw new ResourceAccessDeniedException();
                if (await repository.FindByScheduleAsync(scheduleId, token) is not null)
                    throw new AttendanceAlreadyRecordedException();

                var now = clock.GetUtcNow();
                AttendanceSchedule.EnsureRecordable(schedule, currentUser, now);
                var recordedAt = now.UtcDateTime;
                var list = AttendanceList.Record(
                    schedule,
                    AttendanceSchedule.ReadPresence(request?.Entries),
                    userId,
                    recordedAt,
                    recordedAt.ToBoliviaDate()
                );
                repository.Add(list);
                await repository.SaveChangesAsync(token);
                await approvals.RecalculateAsync(
                    schedule.TrainingModuleSessionId,
                    recordedAt,
                    token
                );

                var recorded = await repository.FindByScheduleAsync(scheduleId, token);
                return AttendanceSchedule.ToDto(schedule, recorded, currentUser, clock);
            },
            cancellationToken
        );
    }
}
