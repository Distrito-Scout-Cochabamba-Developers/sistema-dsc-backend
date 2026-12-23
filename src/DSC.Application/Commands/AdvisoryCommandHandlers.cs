using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>El asesor acepta; si era el revisor y quedan envíos por revisar, la revisión pasa a otro candidato.</summary>
public class AcceptAdvisoryCommandHandler(
    AdvisoryTransition transition,
    IReviewCommissionRepository commission,
    IBookletRepository booklets,
    IReviewerAssigner reviewers,
    IUnitOfWork unitOfWork
)
{
    public Task<AdvisoryDto> HandleAsync(long id, CancellationToken cancellationToken = default) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                // Antes que el cuadernillo, porque aceptar puede exigir otro revisor.
                await commission.LockAsync(ct);
                var accepted = await transition.ExecuteAsync(
                    id,
                    (advisory, actorId, now) => advisory.Accept(actorId, now),
                    (advisory, _) => AdvisoryNotifications.Accepted(advisory),
                    ct
                );
                var advisorId = accepted.Advisor.PersonId;
                var booklet = (await booklets.FindByIdForUpdateAsync(accepted.BookletId, ct))!;
                if (booklet.NeedsReviewer && booklet.IsReviewedBy(advisorId))
                    await reviewers.ReassignAsync(booklet, advisorId, ct);
                return accepted;
            },
            cancellationToken
        );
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
