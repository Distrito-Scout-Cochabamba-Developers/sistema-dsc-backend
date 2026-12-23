using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence.Repositories;

public class BranchHistoryRepository(ScoutDbContext dbContext) : IBranchHistoryRepository
{
    private const string CurrentPrimaryIndex = "ux_scout_affiliation_person_current_primary";

    public async Task<IReadOnlyList<ScoutAffiliation>> ListByPersonAsync(
        long personId,
        CancellationToken cancellationToken
    ) =>
        await WithCatalogs()
            .AsNoTracking()
            .Where(x => x.PersonId == personId)
            .ToListAsync(cancellationToken);

    public Task<ScoutAffiliation?> FindAsync(long id, CancellationToken cancellationToken) =>
        WithCatalogs().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<long?> FindPersonIdAsync(long id, CancellationToken cancellationToken) =>
        dbContext
            .ScoutAffiliations.Where(x => x.Id == id)
            .Select(x => (long?)x.PersonId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ScoutGroup?> FindScoutGroupAsync(long id, CancellationToken cancellationToken) =>
        dbContext.ScoutGroups.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<Branch?> FindBranchByCodeAsync(string code, CancellationToken cancellationToken) =>
        dbContext.Branches.FirstOrDefaultAsync(x => x.Code == code, cancellationToken);

    public Task<ScoutPosition?> FindScoutPositionAsync(
        short id,
        CancellationToken cancellationToken
    ) => dbContext.ScoutPositions.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public void Add(ScoutAffiliation record) => dbContext.ScoutAffiliations.Add(record);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: CurrentPrimaryIndex
                    }
            )
        {
            dbContext.ChangeTracker.Clear();
            throw new CurrentPrimaryBranchExistsException();
        }
    }

    private IQueryable<ScoutAffiliation> WithCatalogs() =>
        dbContext
            .ScoutAffiliations.Include(x => x.ScoutGroup)
            .Include(x => x.Branch)
            .Include(x => x.ScoutPosition);
}
