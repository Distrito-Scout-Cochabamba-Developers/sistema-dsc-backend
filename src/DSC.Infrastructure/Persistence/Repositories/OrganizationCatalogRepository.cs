using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure.Persistence.Repositories;

public class OrganizationCatalogRepository(ScoutDbContext dbContext)
    : IOrganizationCatalogRepository
{
    public async Task<IReadOnlyList<ScoutGroup>> ListActiveScoutGroupsAsync(
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .ScoutGroups.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Branch>> ListBranchesAsync(
        CancellationToken cancellationToken
    ) => await dbContext.Branches.AsNoTracking().OrderBy(x => x.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ScoutPosition>> ListScoutPositionsAsync(
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .ScoutPositions.AsNoTracking()
            .OrderBy(x => x.Id)
            .ToListAsync(cancellationToken);
}
