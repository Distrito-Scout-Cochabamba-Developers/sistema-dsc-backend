using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;

namespace DSC.Application.Queries;

public class ListPendingConfirmationsQueryHandler(
    IPendingConfirmationQuery pending,
    ICurrentUser user
)
{
    public Task<IReadOnlyList<PendingConfirmationDto>> HandleAsync(
        CancellationToken cancellationToken = default
    )
    {
        user.RequireTrainingManager();
        return pending.ListAsync(cancellationToken);
    }
}
