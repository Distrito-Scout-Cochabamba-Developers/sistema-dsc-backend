using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <param name="ProgrammingId">Programación a la que pertenece la sesión.</param>
/// <param name="ScheduleId">Sesión que se cancela.</param>
public record class CancelScheduleCommand(long ProgrammingId, long ScheduleId, string? Reason);

/// <summary>Cancela una sesión y vuelve a evaluar los módulos con las sesiones que quedan.</summary>
public class CancelScheduleCommandHandler(
    ITrainingModuleSessionRepository programmings,
    ModuleApprovalRecalculator approvals,
    ICurrentUser user,
    TimeProvider clock,
    IUnitOfWork unitOfWork
)
{
    public Task<AdminModuleSessionDto> HandleAsync(
        CancelScheduleCommand command,
        CancellationToken cancellationToken = default
    )
    {
        var userId = user.Id ?? throw new ResourceAccessDeniedException();
        return unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                await programmings.LockProgrammingAsync(command.ProgrammingId, token);
                var programming =
                    await programmings.GetByIdForEditAsync(command.ProgrammingId, token)
                    ?? throw new KeyNotFoundException(
                        $"No se encontró ninguna programación con el id '{command.ProgrammingId}'."
                    );
                var now = clock.GetUtcNow();
                programming.CancelSchedule(command.ScheduleId, now, userId, command.Reason);
                await programmings.SaveChangesAsync(token);
                await approvals.RecalculateAsync(programming.Id, now.UtcDateTime, token);

                var reloaded =
                    await programmings.GetByIdForCalendarAsync(programming.Id, token)
                    ?? throw new InvalidOperationException(
                        "La sesión se canceló pero no se pudo recargar la programación."
                    );
                return AdminSessionMapping.ToDto(reloaded, now);
            },
            cancellationToken
        );
    }
}
