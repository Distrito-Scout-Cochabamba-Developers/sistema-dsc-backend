using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public record class CancelTrainingModuleSessionCommand(long SessionId, string? Reason = null);

public class CancelTrainingModuleSessionCommandHandler(
    ITrainingModuleSessionRepository sessionRepository,
    ICurrentUser? currentUser = null,
    TimeProvider? timeProvider = null,
    IUnitOfWork? unitOfWork = null
)
{
    public const int MaxReasonLength = 255;

    public async Task<AdminModuleSessionDto> HandleAsync(
        CancelTrainingModuleSessionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        if (unitOfWork is not null)
            return await unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    await sessionRepository.LockProgrammingAsync(command.SessionId, token);
                    return await CancelAsync(command, token);
                },
                cancellationToken
            );
        return await CancelAsync(command, cancellationToken);
    }

    private async Task<AdminModuleSessionDto> CancelAsync(
        CancelTrainingModuleSessionCommand command,
        CancellationToken cancellationToken
    )
    {
        var trimmedReason = string.IsNullOrWhiteSpace(command.Reason)
            ? null
            : command.Reason.Trim();
        if (trimmedReason is { Length: > MaxReasonLength })
            throw new RequestValidationException(
                $"El motivo de cancelación no puede superar los {MaxReasonLength} caracteres."
            );

        var nowUtc = (timeProvider ?? TimeProvider.System).GetUtcNow();

        var session =
            await sessionRepository.GetByIdForEditAsync(command.SessionId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"No se encontró ninguna programación con el id '{command.SessionId}'."
            );

        session.EnsureCanCancel(nowUtc);

        var cancelledStatus = await sessionRepository.GetOrCreateStatusByCodeAsync(
            "CANCELLED",
            "Cancelada",
            cancellationToken
        );

        session.Cancel(nowUtc, cancelledStatus, currentUser?.Id, trimmedReason);
        await sessionRepository.SaveChangesAsync(cancellationToken);

        var reloaded =
            await sessionRepository.GetByIdForCalendarAsync(session.Id, cancellationToken)
            ?? throw new InvalidOperationException(
                "La programación se canceló pero no se pudo recargar."
            );

        return AdminSessionMapping.ToDto(reloaded, nowUtc);
    }
}
