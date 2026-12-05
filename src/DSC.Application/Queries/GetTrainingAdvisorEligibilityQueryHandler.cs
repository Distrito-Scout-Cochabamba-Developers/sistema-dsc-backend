using DSC.Application.Authorization;
using DSC.Application.DTOs;

namespace DSC.Application.Queries;

public class GetTrainingAdvisorEligibilityQueryHandler(
    IResourceAccessGuard guard,
    LeaderTrainingLevelsQuery query
)
{
    public Task<TrainingAdvisorEligibilityDto> HandleAsync(
        long personId,
        CancellationToken cancellationToken = default
    )
    {
        guard.EnsureCanAccess(personId, [.. TrainingHistoryReadRoles.All]);
        return query.GetAdvisorEligibilityAsync(personId, cancellationToken);
    }
}
