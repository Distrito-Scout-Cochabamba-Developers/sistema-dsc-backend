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
    ) => [.. (await ListDetailsAsync(cancellationToken)).Select(x => x.Candidate)];

    public async Task<IReadOnlyList<ReviewerCandidateDetails>> ListDetailsAsync(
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
                            .Select(a => new { a.ScoutGroupId, a.ScoutGroup.Name })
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

        return rows.Select(x => new ReviewerCandidateDetails(
                new ReviewerCandidate(
                    x.PersonId,
                    x.ScoutGroup?.ScoutGroupId,
                    x.LedBranchCodes,
                    x.ActiveReviews
                ),
                x.FullName,
                x.ScoutGroup?.Name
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
