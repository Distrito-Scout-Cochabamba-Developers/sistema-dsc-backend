using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class ReviewerCandidateQuery(ScoutDbContext db) : IReviewerCandidateQuery
{
    public async Task<IReadOnlyList<ReviewerCandidate>> ListAsync(
        CancellationToken cancellationToken
    )
    {
        var rows = await db
            .ReviewCommissionMemberships.AsNoTracking()
            .Where(x => x.Status == ReviewCommissionMembershipStatus.Accepted)
            .Join(
                db.Persons,
                x => x.PersonId,
                p => p.Id,
                (x, p) =>
                    new
                    {
                        x.PersonId,
                        p.FullName,
                        ScoutGroup = db
                            .ScoutAffiliations.Where(a =>
                                a.PersonId == x.PersonId && a.IsPrimary && a.ValidUntil == null
                            )
                            .Select(a => a.ScoutGroup.Name)
                            .FirstOrDefault(),
                        ScoutGroupId = db
                            .ScoutAffiliations.Where(a =>
                                a.PersonId == x.PersonId && a.IsPrimary && a.ValidUntil == null
                            )
                            .Select(a => (long?)a.ScoutGroupId)
                            .FirstOrDefault(),
                        LedBranchCodes = db
                            .Branches.Where(b => b.Affiliations.Any(a => a.PersonId == x.PersonId))
                            .Select(b => b.Code)
                            .ToList(),
                        ActiveReviews = db.ReviewAssignments.Count(a =>
                            a.ReviewerPersonId == x.PersonId
                            && (
                                a.Status == ReviewAssignmentStatus.Pending
                                || a.Status == ReviewAssignmentStatus.Accepted
                            )
                            && a.Booklet.Status != BookletStatus.LevelConfirmed
                            && a.Booklet.Status != BookletStatus.NotApproved
                        ),
                    }
            )
            .ToListAsync(cancellationToken);

        return rows.Select(x => new ReviewerCandidate(
                x.PersonId,
                x.ScoutGroupId,
                x.LedBranchCodes,
                x.ActiveReviews,
                x.FullName,
                x.ScoutGroup
            ))
            .ToArray();
    }

    public Task<long?> GetCurrentScoutGroupIdAsync(
        long personId,
        CancellationToken cancellationToken
    ) =>
        db
            .ScoutAffiliations.AsNoTracking()
            .Where(a => a.PersonId == personId && a.IsPrimary && a.ValidUntil == null)
            .Select(a => (long?)a.ScoutGroupId)
            .SingleOrDefaultAsync(cancellationToken);
}
