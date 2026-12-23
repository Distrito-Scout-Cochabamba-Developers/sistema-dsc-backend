using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure.Persistence.Repositories;

public class SubmissionRepository(ScoutDbContext dbContext) : ISubmissionRepository
{
    public Task<Submission?> FindByIdAsync(
        long id,
        CancellationToken cancellationToken = default
    ) => WithDetails().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Submission>> ListByBookletAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    ) =>
        await WithDetails()
            .Where(x => x.BookletId == bookletId)
            .OrderBy(x => x.Number)
            .ThenBy(x => x.Version)
            .ToListAsync(cancellationToken);

    private IQueryable<Submission> WithDetails() =>
        dbContext
            .Submissions.AsNoTracking()
            .Include(x => x.Booklet)
            .Include(x => x.SubmittedBy)
            .Include(x => x.Files.OrderBy(f => f.Id))
                .ThenInclude(f => f.File);
}
