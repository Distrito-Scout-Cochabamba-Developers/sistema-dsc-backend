using DSC.Application.Authorization;
using DSC.Application.DTOs;

namespace DSC.Application.Queries;

public class GetLeaderTrainingLevelsQueryHandler(
    IResourceAccessGuard guard,
    LeaderTrainingLevelsQuery query
)
{
    public Task<IReadOnlyList<LeaderTrainingLevelDto>> HandleAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        guard.EnsureCanAccess(personId, [.. TrainingHistoryReadRoles.All]);
        return query.ListAsync(personId, cancellationToken);
    }
}
