using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class AcceptReviewAssignmentCommandHandler(
    IReviewAssignmentRepository assignments,
    IBookletRepository booklets,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<ReviewAssignmentDto> HandleAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        var actorId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (booklet, assignment) = await booklets.LockByAssignmentAsync(
                    assignments,
                    id,
                    ct
                );
                assignment.Accept(actorId, clock.GetUtcNow().UtcDateTime);
                await booklets.SaveChangesAsync(ct);
                return ReviewAssignmentDto.From(assignment, booklet);
            },
            cancellationToken
        );
    }
}

/// <summary>El revisor rechaza y la asignación pasa al siguiente candidato.</summary>
public class RejectReviewAssignmentCommandHandler(
    IReviewAssignmentRepository assignments,
    IBookletRepository booklets,
    IReviewCommissionRepository commission,
    IReviewerAssigner reviewers,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<ReviewAssignmentDto> HandleAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        var actorId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await commission.LockAsync(ct);
                var (booklet, assignment) = await booklets.LockByAssignmentAsync(
                    assignments,
                    id,
                    ct
                );
                assignment.Reject(actorId, clock.GetUtcNow().UtcDateTime);
                await reviewers.ReassignAfterRejectionAsync(booklet, ct);
                return ReviewAssignmentDto.From(assignment, booklet);
            },
            cancellationToken
        );
    }
}

internal static class ReviewAssignmentLocking
{
    /// <summary>Bloquea el cuadernillo de la asignación y devuelve ambos con valores frescos.</summary>
    /// <exception cref="ReviewAssignmentNotFoundException">404</exception>
    public static async Task<(Booklet Booklet, ReviewAssignment Assignment)> LockByAssignmentAsync(
        this IBookletRepository booklets,
        IReviewAssignmentRepository assignments,
        long assignmentId,
        CancellationToken cancellationToken
    )
    {
        var bookletId =
            await assignments.FindBookletIdAsync(assignmentId, cancellationToken)
            ?? throw new ReviewAssignmentNotFoundException();
        var booklet = (await booklets.FindByIdForUpdateAsync(bookletId, cancellationToken))!;
        return (booklet, booklet.ReviewAssignments.Single(x => x.Id == assignmentId));
    }
}
