using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence.Repositories;

public class BookletRepository(ScoutDbContext dbContext) : IBookletRepository
{
    public Task<Booklet?> FindByIdAsync(long id, CancellationToken cancellationToken = default) =>
        WithDetails().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<Booklet?> FindByIdForUpdateAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        if (dbContext.Database.IsRelational())
        {
            var locked = await dbContext
                .Database.SqlQuery<long>(
                    $"SELECT id AS \"Value\" FROM booklet WHERE id = {id} FOR UPDATE"
                )
                .ToListAsync(cancellationToken);
            if (locked.Count == 0)
                return null;
        }

        dbContext.ForgetBooklet(id);
        return await WithDetails().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task LockManyForUpdateAsync(
        IEnumerable<long> bookletIds,
        CancellationToken cancellationToken = default
    )
    {
        if (!dbContext.Database.IsRelational())
            return;

        var ordered = bookletIds.Distinct().Order().ToArray();
        if (ordered.Length == 0)
            return;

        await dbContext
            .Database.SqlQuery<long>(
                $"SELECT id AS \"Value\" FROM booklet WHERE id = ANY({ordered}) ORDER BY id ASC FOR UPDATE"
            )
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<long>> ListLeaderIdsAsync(
        IReadOnlyCollection<long> bookletIds,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .Booklets.Where(x => bookletIds.Contains(x.Id))
            .Select(x => x.LeaderPersonId)
            .Distinct()
            .Order()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Booklet>> ListByLeaderAsync(
        long leaderPersonId,
        CancellationToken cancellationToken = default
    ) =>
        await WithDetails()
            .AsNoTracking()
            .Where(x => x.LeaderPersonId == leaderPersonId)
            .OrderByDescending(x => x.StartedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken);

    public Task<Booklet?> FindBySubmissionFileAsync(
        long fileId,
        CancellationToken cancellationToken = default
    ) =>
        WithDetails()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Submissions.Any(s => s.Files.Any(f => f.FileId == fileId)),
                cancellationToken
            );

    public void Add(Booklet booklet) => dbContext.Booklets.Add(booklet);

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
                        ConstraintName: BookletConfiguration.ActiveLeaderLevelIndex
                            or AdvisoryConfiguration.OpenBookletAdvisoryIndex
                            or SubmissionConfiguration.SequenceIndex
                    } unique
            )
        {
            dbContext.ChangeTracker.Clear();
            throw unique.ConstraintName switch
            {
                BookletConfiguration.ActiveLeaderLevelIndex => new BookletAlreadyActiveException(),
                SubmissionConfiguration.SequenceIndex => new SubmissionOutOfSequenceException(),
                _ => new OpenAdvisoryAlreadyExistsException(),
            };
        }
    }

    private IQueryable<Booklet> WithDetails() =>
        dbContext
            .Booklets.Include(x => x.Leader)
            .Include(x => x.ClosedBy)
            .Include(x => x.TrainingLevel)
            .Include(x => x.RejectedBranch)
            .Include(x => x.Branch)
            .Include(x => x.Submissions.OrderBy(s => s.Number).ThenBy(s => s.Version))
            .Include(x => x.ReviewAssignments.OrderBy(a => a.Id))
                .ThenInclude(a => a.Reviewer)
            .Include(x => x.Advisories.OrderBy(a => a.RequestedAt).ThenBy(a => a.Id))
                .ThenInclude(a => a.Advisor)
            .Include(x => x.Advisories.OrderBy(a => a.RequestedAt).ThenBy(a => a.Id))
                .ThenInclude(a => a.Changes.OrderBy(c => c.ChangedAt).ThenBy(c => c.Id))
                    .ThenInclude(c => c.ChangedBy)
            .AsSplitQuery();
}
