using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class AssignReviewerCommandHandler(
    IBookletRepository booklets,
    IReviewCommissionRepository commission,
    IUnitOfWork unitOfWork,
    ICurrentUser user,
    TimeProvider clock,
    INotificationPublisher notifications,
    BookletDtoFactory factory
)
{
    public Task<BookletDto> HandleAsync(
        long id,
        AssignReviewerDto request,
        CancellationToken cancellationToken
    )
    {
        var actor = user.RequireTrainingManager();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await commission.LockAsync(ct);
                var booklet =
                    await booklets.FindByIdForUpdateAsync(id, ct)
                    ?? throw new BookletNotFoundException();
                booklet.EnsureReassignable();
                var previous = booklet.CurrentReviewAssignment;
                if (previous?.Id != request.ExpectedAssignmentId)
                    throw new ReviewAssignmentChangedException();
                var reviewer = request.ReviewerPersonId;
                if (
                    !booklet.CanAssignManually(reviewer)
                    || !(await commission.ListMemberPersonIdsAsync(ct)).Contains(reviewer)
                )
                    throw new ReviewerNotEligibleException();
                var now = clock.GetUtcNow().UtcDateTime;
                booklet.ReleaseReviewer(actor, now);
                var assignment = await booklets.SaveHandoverAsync(
                    _ =>
                        Task.FromResult<ReviewAssignment?>(
                            booklet.AssignManually(reviewer, actor, now, request.Reason)
                        ),
                    ct
                );
                await notifications.PublishAsync(
                    ReviewAssignmentNotifications.Assigned(booklet, assignment!.Id),
                    [reviewer],
                    ct
                );
                if (previous is not null)
                    await notifications.PublishAsync(
                        ReviewAssignmentNotifications.Replaced(booklet, previous.Id),
                        [previous.ReviewerPersonId],
                        ct
                    );
                return await factory.CreateAsync((await booklets.FindByIdAsync(id, ct))!, ct);
            },
            cancellationToken
        );
    }
}

public class MarkBookletNotApprovedCommandHandler(
    IBookletRepository booklets,
    IReviewCommissionRepository commission,
    IUnitOfWork unitOfWork,
    ICurrentUser user,
    TimeProvider clock,
    INotificationPublisher notifications,
    BookletDtoFactory factory
)
{
    public Task<BookletDto> HandleAsync(
        long id,
        MarkNotApprovedDto request,
        CancellationToken cancellationToken
    )
    {
        var actor = user.RequireTrainingManager();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await commission.LockAsync(ct);
                var booklet =
                    await booklets.FindByIdForUpdateAsync(id, ct)
                    ?? throw new BookletNotFoundException();
                booklet.MarkNotApproved(actor, clock.GetUtcNow().UtcDateTime, request.Reason);
                await booklets.SaveChangesAsync(ct);
                await notifications.PublishAsync(
                    ReviewAssignmentNotifications.NotApproved(booklet, false),
                    [booklet.LeaderPersonId],
                    ct
                );
                if (booklet.ClosureAdvisorPersonId is long advisor)
                    await notifications.PublishAsync(
                        ReviewAssignmentNotifications.NotApproved(booklet, true),
                        [advisor],
                        ct
                    );
                return await factory.CreateAsync((await booklets.FindByIdAsync(id, ct))!, ct);
            },
            cancellationToken
        );
    }
}
