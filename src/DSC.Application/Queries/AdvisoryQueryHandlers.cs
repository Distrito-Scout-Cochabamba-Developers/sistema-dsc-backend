using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class ListMyAdvisoriesQueryHandler(
    IAdvisoryRepository advisories,
    ILeaderBranchQuery branches,
    ICurrentUser currentUser
)
{
    public async Task<IReadOnlyList<MyAdvisoryDto>> HandleAsync(
        CancellationToken cancellationToken = default
    )
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        var mine = await advisories.ListByAdvisorAsync(personId, cancellationToken);
        var leaderIds = mine.Where(x => x.Status == AdvisoryStatus.Accepted)
            .Select(x => x.Booklet.LeaderPersonId)
            .Distinct()
            .ToArray();
        var currentBranches = await branches.GetCurrentBranchesAsync(leaderIds, cancellationToken);
        return mine.Select(x =>
                MyAdvisoryDto.From(
                    x,
                    currentBranches.GetValueOrDefault(x.Booklet.LeaderPersonId)?.Code
                )
            )
            .ToArray();
    }
}

public class ListAdvisoriesQueryHandler(IAdvisoryRepository advisories, BookletAccess access)
{
    public async Task<IReadOnlyList<AdvisoryDto>> HandleAsync(
        long? bookletId,
        CancellationToken cancellationToken = default
    )
    {
        access.EnsureSupervision();
        var all = await advisories.ListAsync(bookletId, cancellationToken);
        return all.Select(AdvisoryDto.From).ToArray();
    }
}
