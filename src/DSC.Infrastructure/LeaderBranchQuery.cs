using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class LeaderBranchQuery(ScoutDbContext db) : ILeaderBranchQuery
{
    public Task<BranchDto?> GetCurrentBranchAsync(
        long personId,
        CancellationToken cancellationToken = default
    ) =>
        db
            .ScoutAffiliations.AsNoTracking()
            .Where(a => a.PersonId == personId && a.IsPrimary && a.ValidUntil == null)
            .Select(a => new BranchDto(a.Branch.Code, a.Branch.Name))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BranchDto>> GetPastBranchesAsync(
        long personId,
        CancellationToken cancellationToken = default
    ) =>
        await db
            .Branches.AsNoTracking()
            .Where(b => b.Affiliations.Any(a => a.PersonId == personId && a.ValidUntil != null))
            .OrderBy(b => b.Id)
            .Select(b => new BranchDto(b.Code, b.Name))
            .ToListAsync(cancellationToken);
}
