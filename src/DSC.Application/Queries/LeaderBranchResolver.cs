using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

/// <summary>Rama actual del dirigente como fila del catálogo, para guardarla en su cuadernillo.</summary>
public class LeaderBranchResolver(
    ILeaderBranchQuery branches,
    IOrganizationCatalogRepository catalog
)
{
    /// <exception cref="LeaderWithoutBranchException">409</exception>
    public async Task<Branch> GetCurrentAsync(
        long leaderPersonId,
        CancellationToken cancellationToken
    )
    {
        var current =
            await branches.GetCurrentBranchAsync(leaderPersonId, cancellationToken)
            ?? throw new LeaderWithoutBranchException();
        return (await catalog.ListBranchesAsync(cancellationToken)).Single(branch =>
            branch.Code == current.Code
        );
    }
}
