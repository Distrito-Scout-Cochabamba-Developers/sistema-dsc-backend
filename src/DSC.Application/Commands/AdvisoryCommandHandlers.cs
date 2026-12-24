using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>
/// El asesor acepta, salvo que ya no sea elegible y la solicitud quede cancelada. Si era el revisor y quedan envíos
/// por revisar, la revisión pasa a otro candidato.
/// </summary>
public class AcceptAdvisoryCommandHandler(
    AdvisoryTransition transition,
    IReviewCommissionRepository commission,
    IBookletRepository booklets,
    ILeaderTrainingLevelRepository levels,
    IReviewerAssigner reviewers,
    IUnitOfWork unitOfWork
)
{
    public async Task<AdvisoryDto> HandleAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        var answered = await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                // Antes que el cuadernillo, porque aceptar puede exigir otro revisor.
                await commission.LockAsync(ct);
                var answer = await transition.ExecuteAsync(
                    id,
                    async (advisory, actorId, now, token) =>
                        advisory.TryAccept(
                            actorId,
                            await levels.ListByPersonAsync(actorId, token),
                            now
                        ),
                    (advisory, _) =>
                        advisory.Status == AdvisoryStatus.Cancelled
                            ? AdvisoryNotifications.Cancelled(advisory)
                            : AdvisoryNotifications.Accepted(advisory),
                    ct
                );
                if (answer.Status == AdvisoryStatusCodes.Cancelled)
                    return answer;
                var advisorId = answer.Advisor.PersonId;
                var booklet = (await booklets.FindByIdForUpdateAsync(answer.BookletId, ct))!;
                if (booklet.NeedsReviewer && booklet.IsReviewedBy(advisorId))
                    await reviewers.ReassignAsync(booklet, advisorId, ct);
                return answer;
            },
            cancellationToken
        );
        // Con la transacción ya confirmada: lanzarla antes desharía la cancelación.
        return answered.Status == AdvisoryStatusCodes.Cancelled
            ? throw new AdvisoryCancelledException()
            : answered;
    }
}

public class RejectAdvisoryCommandHandler(AdvisoryTransition transition)
{
    public Task<AdvisoryDto> HandleAsync(long id, CancellationToken cancellationToken = default) =>
        transition.ExecuteAsync(
            id,
            (advisory, actorId, now) => advisory.Reject(actorId, now),
            (advisory, _) => AdvisoryNotifications.Rejected(advisory),
            cancellationToken
        );
}

public class TerminateAdvisoryCommandHandler(AdvisoryTransition transition)
{
    public Task<AdvisoryDto> HandleAsync(
        long id,
        TerminateAdvisoryDto? request,
        CancellationToken cancellationToken = default
    ) =>
        transition.ExecuteAsync(
            id,
            (advisory, actorId, now) => advisory.Terminate(actorId, now, request?.Reason),
            (advisory, actorId) =>
                actorId == advisory.Booklet.LeaderPersonId
                    ? AdvisoryNotifications.TerminatedByLeader(advisory)
                    : AdvisoryNotifications.TerminatedByAdvisor(advisory),
            cancellationToken
        );
}
