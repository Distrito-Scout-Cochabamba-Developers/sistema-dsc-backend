using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure.Persistence.Repositories;

public class ReviewAssignmentRepository(ScoutDbContext dbContext) : IReviewAssignmentRepository
{
    public Task<long?> FindBookletIdAsync(long id, CancellationToken cancellationToken = default) =>
        dbContext
            .ReviewAssignments.Where(x => x.Id == id)
            .Select(x => (long?)x.BookletId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<long>> ListBookletIdsNeedingReviewerAsync(
        long reviewerPersonId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .ReviewAssignments.Where(x =>
                x.ReviewerPersonId == reviewerPersonId
                && (
                    x.Status == ReviewAssignmentStatus.Pending
                    || x.Status == ReviewAssignmentStatus.Accepted
                )
                && x.Booklet.Status != BookletStatus.LevelConfirmed
                && x.Booklet.Status != BookletStatus.NotApproved
                && x.Booklet.Status != BookletStatus.ThirdSubmissionApproved
            )
            .Select(x => x.BookletId)
            .Order()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ReviewAssignment>> ListByReviewerAsync(
        long reviewerPersonId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .ReviewAssignments.AsNoTracking()
            .Where(x => x.ReviewerPersonId == reviewerPersonId)
            .Include(x => x.Booklet.Leader)
            .Include(x => x.Booklet.TrainingLevel)
            .Include(x => x.Booklet.Branch)
            .Include(x => x.Booklet.Submissions)
            .OrderByDescending(x => x.AssignedAt)
            .ThenByDescending(x => x.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public Task<bool> ExistsForReviewerAsync(
        long reviewerPersonId,
        CancellationToken cancellationToken = default
    ) =>
        dbContext.ReviewAssignments.AnyAsync(
            x => x.ReviewerPersonId == reviewerPersonId,
            cancellationToken
        );
}
