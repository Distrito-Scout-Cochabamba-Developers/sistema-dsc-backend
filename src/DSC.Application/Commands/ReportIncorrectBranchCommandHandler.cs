using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Application.Queries;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>El asesor indica que la rama actual del dirigente no es correcta antes del primer envío.</summary>
public class ReportIncorrectBranchCommandHandler(
    IBookletRepository booklets,
    LeaderBranchResolver branches,
    INotificationPublisher notifications,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task HandleAsync(long bookletId, CancellationToken cancellationToken = default)
    {
        var advisorId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var booklet =
                    await booklets.FindByIdForUpdateAsync(bookletId, ct)
                    ?? throw new BookletNotFoundException();
                if (!booklet.IsAdvisedBy(advisorId))
                    throw new ResourceAccessDeniedException();

                var branch = await branches.GetCurrentAsync(booklet.LeaderPersonId, ct);
                if (booklet.IsBranchUpdatePending(branch.Id))
                    return false;

                booklet.ReportIncorrectBranch(branch.Id, clock.GetUtcNow().UtcDateTime);
                await booklets.SaveChangesAsync(ct);
                await notifications.PublishAsync(
                    SubmissionNotifications.BranchUpdateRequested(
                        booklet,
                        booklet.Advisories.First(a => a.AdvisorPersonId == advisorId).Advisor,
                        branch.Name
                    ),
                    [booklet.LeaderPersonId],
                    ct
                );
                return true;
            },
            cancellationToken
        );
    }
}
