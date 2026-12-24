using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>Corrige una lista anotada, deja constancia de cada cambio y vuelve a evaluar los módulos.</summary>
public class CorrectAttendanceListCommandHandler(
    IAttendanceListRepository repository,
    ModuleApprovalRecalculator approvals,
    ICurrentUser currentUser,
    TimeProvider clock,
    IUnitOfWork unitOfWork
)
{
    public async Task<AttendanceListDto> HandleAsync(
        long scheduleId,
        CorrectAttendanceListDto? request,
        CancellationToken cancellationToken = default
    )
    {
        if (!AttendanceListAccess.CanCorrect(currentUser))
            throw new ResourceAccessDeniedException();
        var userId = currentUser.Id ?? throw new ResourceAccessDeniedException();
        return await unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                await repository.LockProgrammingForScheduleAsync(scheduleId, token);
                var schedule =
                    await repository.FindScheduleAsync(scheduleId, token)
                    ?? throw new KeyNotFoundException("No se encontró la sesión.");
                var presence = AttendanceSchedule.ReadPresence(request?.Entries);
                var list =
                    await repository.FindForCorrectionAsync(scheduleId, token)
                    ?? throw new AttendanceNotRecordedException();

                var correctedAt = clock.GetUtcNow().UtcDateTime;
                repository.AddCorrections(
                    list.Correct(presence, request?.Reason, userId, correctedAt)
                );
                await repository.SaveChangesAsync(token);
                await approvals.RecalculateAsync(
                    schedule.TrainingModuleSessionId,
                    correctedAt,
                    token
                );

                var corrected = await repository.FindByScheduleAsync(scheduleId, token);
                return AttendanceSchedule.ToDto(schedule, corrected, currentUser, clock);
            },
            cancellationToken
        );
    }
}
