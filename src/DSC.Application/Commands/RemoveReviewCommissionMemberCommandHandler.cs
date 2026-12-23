using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>Da de baja a un miembro de la Comisión Revisora y reasigna sus revisiones en curso, salvo las que ya terminaron.</summary>
public class RemoveReviewCommissionMemberCommandHandler(
    IReviewCommissionRepository commission,
    IReviewAssignmentRepository assignments,
    IBookletRepository booklets,
    IReviewerAssigner reviewers,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<ReviewCommissionMembershipDto> HandleAsync(
        long membershipId,
        RemoveReviewCommissionMemberDto? request,
        CancellationToken cancellationToken = default
    )
    {
        var userId = currentUser.Id ?? throw new ResourceAccessDeniedException();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await commission.LockAsync(ct);
                var membership =
                    await commission.FindForUpdateAsync(membershipId, ct)
                    ?? throw new ReviewCommissionMemberNotFoundException();
                membership.Remove(userId, request?.Reason, clock.GetUtcNow().UtcDateTime);
                await commission.SaveAsync(ct);

                await ReassignReviewsAsync(membership.PersonId, ct);
                return ReviewCommissionMembershipMapping.ToDto(
                    (await commission.FindByIdAsync(membershipId, ct))!
                );
            },
            cancellationToken
        );
    }

    private async Task ReassignReviewsAsync(long personId, CancellationToken cancellationToken)
    {
        var bookletIds = await assignments.ListBookletIdsNeedingReviewerAsync(
            personId,
            cancellationToken
        );
        await booklets.LockManyForUpdateAsync(bookletIds, cancellationToken);
        foreach (var bookletId in bookletIds)
        {
            var booklet = (await booklets.FindByIdForUpdateAsync(bookletId, cancellationToken))!;
            // Pudo cerrarse o aprobarse su tercer envío mientras se esperaba su bloqueo.
            if (booklet.NeedsReviewer && booklet.IsReviewedBy(personId))
                await reviewers.ReassignAsync(booklet, currentUser.PersonId, cancellationToken);
        }
    }
}
