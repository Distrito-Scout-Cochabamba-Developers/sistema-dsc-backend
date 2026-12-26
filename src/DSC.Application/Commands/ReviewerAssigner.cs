using DSC.Application.Authorization;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Commands;

/// <summary>
/// Elige al revisor de un cuadernillo y le avisa; sin candidatos, avisa a los Responsables de Formación
/// Distrital.
/// </summary>
public class ReviewerAssigner(
    IBookletRepository booklets,
    IReviewerCandidateQuery candidates,
    IRoleHolderQuery roleHolders,
    INotificationPublisher notifications,
    TimeProvider clock
) : IReviewerAssigner
{
    public Task AssignAsync(Booklet booklet, CancellationToken cancellationToken) =>
        HandOverAsync(booklet, cancellationToken);

    public Task ReassignAfterRejectionAsync(Booklet booklet, CancellationToken cancellationToken) =>
        HandOverAsync(booklet, cancellationToken);

    public async Task ReplaceUnavailableAsync(
        long bookletId,
        long reviewerPersonId,
        long? actorPersonId,
        CancellationToken cancellationToken
    )
    {
        var booklet = (await booklets.FindByIdForUpdateAsync(bookletId, cancellationToken))!;
        // Pudo cambiar de revisor, cerrarse o aprobarse su tercer envío mientras se esperaba su bloqueo.
        if (!booklet.NeedsReviewer || !booklet.IsReviewedBy(reviewerPersonId))
            return;
        booklet.ReleaseReviewer(actorPersonId, clock.GetUtcNow().UtcDateTime);
        await HandOverAsync(booklet, cancellationToken);
    }

    private async Task HandOverAsync(Booklet booklet, CancellationToken cancellationToken)
    {
        var assignment = await booklets.SaveReleaseThenAssignAsync(
            async ct =>
                await SelectAsync(booklet.Id, ct) is { } selected
                    ? booklet.AssignReviewer(selected.PersonId, clock.GetUtcNow().UtcDateTime)
                    : null,
            cancellationToken
        );
        if (assignment is null)
            await notifications.PublishAsync(
                ReviewAssignmentNotifications.NoReviewerAvailable(booklet),
                await roleHolders.ListActivePersonIdsAsync(
                    SystemRoles.DistrictTrainingManager,
                    clock.GetBoliviaToday(),
                    cancellationToken
                ),
                cancellationToken
            );
        else
            await notifications.PublishAsync(
                ReviewAssignmentNotifications.Assigned(booklet, assignment.Id),
                [assignment.ReviewerPersonId],
                cancellationToken
            );
    }

    private async Task<ReviewerCandidate?> SelectAsync(
        long bookletId,
        CancellationToken cancellationToken
    )
    {
        // Copia recién leída: al fijar la rama, el cuadernillo en memoria solo tiene su identificador.
        var current = (await booklets.FindByIdAsync(bookletId, cancellationToken))!;
        return ReviewerSelector.Select(
            new ReviewerPreferences(
                await candidates.GetCurrentScoutGroupIdAsync(
                    current.LeaderPersonId,
                    cancellationToken
                ),
                current.Branch!.Code
            ),
            (await candidates.ListAsync(cancellationToken)).Where(candidate =>
                current.CanAssignAutomatically(candidate.PersonId)
            ),
            Random.Shared
        );
    }
}
