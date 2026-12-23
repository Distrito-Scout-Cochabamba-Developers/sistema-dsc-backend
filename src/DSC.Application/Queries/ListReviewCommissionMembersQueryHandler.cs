using DSC.Application.DTOs;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class ListReviewCommissionMembersQueryHandler(IReviewCommissionRepository repository)
{
    public async Task<IReadOnlyList<ReviewCommissionMembershipDto>> HandleAsync(
        CancellationToken cancellationToken = default
    )
    {
        var memberships = await repository.ListAsync(cancellationToken);
        return memberships.Select(ReviewCommissionMembershipMapping.ToDto).ToArray();
    }
}
