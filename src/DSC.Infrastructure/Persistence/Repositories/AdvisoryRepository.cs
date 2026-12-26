using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence.Repositories;

public class AdvisoryRepository(ScoutDbContext dbContext) : IAdvisoryRepository
{
    public Task<Advisory?> FindByIdAsync(long id, CancellationToken cancellationToken = default) =>
        WithDetails().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<Advisory?> FindByIdForUpdateAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        if (dbContext.Database.IsRelational())
        {
            var bookletId = await dbContext
                .Advisories.AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => (long?)x.BookletId)
                .FirstOrDefaultAsync(cancellationToken);
            if (bookletId is null)
                return null;

            await dbContext
                .Database.SqlQuery<long>(
                    $"SELECT id AS \"Value\" FROM booklet WHERE id = {bookletId.Value} FOR UPDATE"
                )
                .ToListAsync(cancellationToken);
            dbContext.ForgetBooklet(bookletId.Value);
        }

        return await WithDetails().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Advisory>> ListByBookletAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    ) =>
        await WithDetails()
            .AsNoTracking()
            .Where(x => x.BookletId == bookletId)
            .OrderBy(x => x.RequestedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Advisory>> ListAsync(
        long? bookletId,
        CancellationToken cancellationToken = default
    ) =>
        await WithDetails()
            .AsNoTracking()
            .Where(x => bookletId == null || x.BookletId == bookletId)
            .OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Advisory>> ListByAdvisorAsync(
        long advisorPersonId,
        CancellationToken cancellationToken = default
    ) =>
        await WithDetails()
            .Include(x => x.Booklet)
                .ThenInclude(b => b.Submissions)
            .AsNoTracking()
            .Where(x => x.AdvisorPersonId == advisorPersonId)
            .OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken);

    public Task<bool> ExistsForAdvisorAsync(
        long advisorPersonId,
        CancellationToken cancellationToken = default
    ) =>
        dbContext.Advisories.AnyAsync(x => x.AdvisorPersonId == advisorPersonId, cancellationToken);

    public void Add(Advisory advisory) => dbContext.Advisories.Add(advisory);

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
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
                        ConstraintName: AdvisoryConfiguration.OpenBookletAdvisoryIndex
                            or BookletConfiguration.ActiveLeaderLevelIndex
                    } unique
            )
        {
            dbContext.ChangeTracker.Clear();
            throw unique.ConstraintName == AdvisoryConfiguration.OpenBookletAdvisoryIndex
                ? new OpenAdvisoryAlreadyExistsException()
                : new BookletAlreadyActiveException();
        }
    }

    private IQueryable<Advisory> WithDetails() =>
        dbContext
            .Advisories.Include(x => x.Booklet)
                .ThenInclude(b => b.Leader)
            .Include(x => x.Booklet)
                .ThenInclude(b => b.TrainingLevel)
            .Include(x => x.Booklet)
                .ThenInclude(b => b.RejectedBranch)
            .Include(x => x.Advisor)
            .Include(x => x.Changes.OrderBy(c => c.ChangedAt).ThenBy(c => c.Id))
                .ThenInclude(c => c.ChangedBy)
            .AsSplitQuery();
}
