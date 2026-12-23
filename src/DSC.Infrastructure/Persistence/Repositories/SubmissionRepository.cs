using DSC.Domain.Entities;
using DSC.Domain.Enums;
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

    public Task<long?> FindBookletIdAsync(long id, CancellationToken cancellationToken = default) =>
        dbContext
            .Submissions.Where(x => x.Id == id)
            .Select(x => (long?)x.BookletId)
            .SingleOrDefaultAsync(cancellationToken);

    public Task LoadFilesAsync(
        Submission submission,
        CancellationToken cancellationToken = default
    ) => dbContext.Entry(submission).Collection(x => x.Files).LoadAsync(cancellationToken);

    public Task LoadModuleCheckAsync(
        Submission submission,
        CancellationToken cancellationToken = default
    ) =>
        dbContext
            .Entry(submission)
            .Reference(x => x.ModuleCheck)
            .Query()
            .Include(x => x.Modules)
            .LoadAsync(cancellationToken);

    public async Task<IReadOnlyList<long>> ListBookletIdsUnderReviewSinceBeforeAsync(
        DateTime submittedBeforeUtc,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .Submissions.Where(x =>
                x.Status == SubmissionStatus.UnderReview
                && x.SubmittedAt < submittedBeforeUtc
                && x.Booklet.Status != BookletStatus.LevelConfirmed
                && x.Booklet.Status != BookletStatus.NotApproved
            )
            .Select(x => x.BookletId)
            .Distinct()
            .Order()
            .ToListAsync(cancellationToken);

    private IQueryable<Submission> WithDetails() =>
        dbContext
            .Submissions.AsNoTracking()
            .Include(x => x.Booklet.TrainingLevel)
            .Include(x => x.SubmittedBy)
            .Include(x => x.Files.OrderBy(f => f.Id))
                .ThenInclude(f => f.File)
            .Include(x => x.Files)
                .ThenInclude(f => f.Observation)
            .Include(x => x.Review!.Reviewer)
            .Include(x => x.ModuleCheck!.Modules);
}
