using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>
/// Cambio de estado de un vínculo por la persona de la sesión: bloquea el cuadernillo, aplica el cambio y avisa a
/// la otra parte en una sola transacción.
/// </summary>
public class AdvisoryTransition(
    IAdvisoryRepository advisories,
    INotificationPublisher notifications,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    /// <param name="change">Aplica el cambio con la persona y la hora UTC; el dominio valida permisos y estado.</param>
    /// <param name="message">Aviso para la otra parte, según el vínculo ya cambiado y quién lo cambió.</param>
    public Task<AdvisoryDto> ExecuteAsync(
        long advisoryId,
        Action<Advisory, long, DateTime> change,
        Func<Advisory, long, NotificationMessage> message,
        CancellationToken cancellationToken
    )
    {
        var actorId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var advisory =
                    await advisories.FindByIdForUpdateAsync(advisoryId, ct)
                    ?? throw new AdvisoryNotFoundException();
                change(advisory, actorId, clock.GetUtcNow().UtcDateTime);
                await advisories.SaveChangesAsync(ct);

                var leaderId = advisory.Booklet.LeaderPersonId;
                await notifications.PublishAsync(
                    message(advisory, actorId),
                    [actorId == leaderId ? advisory.AdvisorPersonId : leaderId],
                    ct
                );
                return AdvisoryDto.From((await advisories.FindByIdAsync(advisoryId, ct))!);
            },
            cancellationToken
        );
    }
}
