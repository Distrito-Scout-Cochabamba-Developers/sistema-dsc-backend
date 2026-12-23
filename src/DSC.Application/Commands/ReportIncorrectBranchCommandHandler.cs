using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Application.Queries;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <param name="BranchCode">Rama que vio el asesor al indicar que no es correcta.</param>
public sealed record ReportIncorrectBranchRequest(string? BranchCode);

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
    /// <exception cref="BranchMismatchException">409: la rama actual ya no es la que vio el asesor.</exception>
    public Task HandleAsync(
        long bookletId,
        ReportIncorrectBranchRequest request,
        CancellationToken cancellationToken = default
    )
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
                if (string.IsNullOrWhiteSpace(request.BranchCode))
                    throw new RequestValidationException("Indica la rama que no es correcta.");

                var branch = await branches.GetCurrentAsync(booklet.LeaderPersonId, ct);
                if (request.BranchCode != branch.Code)
                    throw new BranchMismatchException();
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
