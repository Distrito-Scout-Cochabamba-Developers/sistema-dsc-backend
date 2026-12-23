using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class BookletTrackingQuery(ScoutDbContext db) : IBookletTrackingQuery
{
    public async Task<BookletTrackingSnapshot> QueryAsync(
        BookletTrackingFilter filter,
        DateOnly today,
        int reviewDays,
        CancellationToken cancellationToken = default
    )
    {
        var query = ApplyFilters(db.Booklets.AsNoTracking(), filter, today, reviewDays);

        var rawRows = await query
            .OrderByDescending(b => b.StartedAt)
            .ThenByDescending(b => b.Id)
            .Select(b => new
            {
                b.Id,
                Leader = new PersonNameRow(
                    b.Leader.Id,
                    b.Leader.FirstName,
                    b.Leader.MiddleName,
                    b.Leader.FirstLastName,
                    b.Leader.SecondLastName
                ),
                LevelCode = b.TrainingLevel.Code,
                LevelName = b.TrainingLevel.Name,
                BranchCode = b.Branch != null ? b.Branch.Code : null,
                BranchName = b.Branch != null ? b.Branch.Name : null,
                ScoutGroup = b
                    .Leader.Affiliations.Where(a => a.IsPrimary && a.ValidUntil == null)
                    .Select(a => new ScoutGroupRow(a.ScoutGroupId, a.ScoutGroup.Name))
                    .FirstOrDefault(),
                Advisor = b
                    .Advisories.Where(a => a.Status == AdvisoryStatus.Accepted)
                    .Select(a => new PersonNameRow(
                        a.Advisor.Id,
                        a.Advisor.FirstName,
                        a.Advisor.MiddleName,
                        a.Advisor.FirstLastName,
                        a.Advisor.SecondLastName
                    ))
                    .FirstOrDefault(),
                Reviewer = b
                    .ReviewAssignments.Where(a =>
                        a.Status == ReviewAssignmentStatus.Pending
                        || a.Status == ReviewAssignmentStatus.Accepted
                    )
                    .Select(a => new PersonNameRow(
                        a.Reviewer.Id,
                        a.Reviewer.FirstName,
                        a.Reviewer.MiddleName,
                        a.Reviewer.FirstLastName,
                        a.Reviewer.SecondLastName
                    ))
                    .FirstOrDefault(),
                b.Status,
                b.StartedAt,
                CurrentSubmission = b
                    .Submissions.OrderByDescending(s => s.Number)
                    .ThenByDescending(s => s.Version)
                    .FirstOrDefault(),
                HasFirstSubmission = b.Submissions.Any(s => s.Number == 1),
                b.PracticeStartDate,
                b.CycleEndDate,
                b.SecondSubmissionDueDate,
                b.ThirdSubmissionDueDate,
                SecondSubmissionFirstSubmittedAt = b
                    .Submissions.Where(s => s.Number == 2)
                    .OrderBy(s => s.Version)
                    .Select(s => (DateTime?)s.SubmittedAt)
                    .FirstOrDefault(),
                ThirdSubmissionFirstSubmittedAt = b
                    .Submissions.Where(s => s.Number == 3)
                    .OrderBy(s => s.Version)
                    .Select(s => (DateTime?)s.SubmittedAt)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var rows = rawRows
            .Select(r => new BookletTrackingRow(
                r.Id,
                r.Leader.ToDto(),
                r.LevelCode,
                r.LevelName,
                r.BranchCode is not null && r.BranchName is not null
                    ? new BranchDto(r.BranchCode, r.BranchName)
                    : null,
                r.ScoutGroup is not null
                    ? new ScoutGroupDto(r.ScoutGroup.Id, r.ScoutGroup.Name)
                    : null,
                r.Advisor?.ToDto(),
                r.Reviewer?.ToDto(),
                r.Status,
                r.StartedAt,
                r.CurrentSubmission,
                r.HasFirstSubmission,
                r.PracticeStartDate,
                r.CycleEndDate,
                r.SecondSubmissionDueDate,
                r.ThirdSubmissionDueDate,
                r.SecondSubmissionFirstSubmittedAt,
                r.ThirdSubmissionFirstSubmittedAt
            ))
            .ToArray();

        var options = await LoadOptionsAsync(cancellationToken);
        return new BookletTrackingSnapshot(rows, options);
    }

    private static IQueryable<Domain.Entities.Booklet> ApplyFilters(
        IQueryable<Domain.Entities.Booklet> query,
        BookletTrackingFilter filter,
        DateOnly today,
        int reviewDays
    )
    {
        if (filter.Status is { } status)
            query = query.Where(b => b.Status == status);

        if (filter.LevelCode is { } levelCode)
            query = query.Where(b => b.TrainingLevel.Code == levelCode);

        if (filter.BranchCode is { } branchCode)
            query = query.Where(b => b.Branch != null && b.Branch.Code == branchCode);

        if (filter.ScoutGroupId is { } scoutGroupId)
            query = query.Where(b =>
                b.Leader.Affiliations.Any(a =>
                    a.IsPrimary && a.ValidUntil == null && a.ScoutGroupId == scoutGroupId
                )
            );

        if (filter.AdvisorPersonId is { } advisorPersonId)
            query = query.Where(b =>
                b.Advisories.Any(a =>
                    a.Status == AdvisoryStatus.Accepted && a.AdvisorPersonId == advisorPersonId
                )
            );

        if (filter.ReviewerPersonId is { } reviewerPersonId)
            query = query.Where(b =>
                b.ReviewAssignments.Any(a =>
                    (
                        a.Status == ReviewAssignmentStatus.Pending
                        || a.Status == ReviewAssignmentStatus.Accepted
                    )
                    && a.ReviewerPersonId == reviewerPersonId
                )
            );

        if (filter.Alert is { } alert)
        {
            var reviewCutoffUtc = today.AddDays(-reviewDays).ToBoliviaDayStartUtc();
            query = alert switch
            {
                TrackingAlert.ReviewOverdue => query.Where(b =>
                    b.Status != BookletStatus.LevelConfirmed
                    && b.Status != BookletStatus.NotApproved
                    && b.Submissions.Any(s =>
                        s.Status == SubmissionStatus.UnderReview && s.SubmittedAt < reviewCutoffUtc
                    )
                ),
                TrackingAlert.KeyDateOverdue => query.Where(b =>
                    b.Status != BookletStatus.LevelConfirmed
                    && b.Status != BookletStatus.NotApproved
                    && (
                        (
                            b.SecondSubmissionDueDate != null
                            && b.SecondSubmissionDueDate < today
                            && !b.Submissions.Any(s => s.Number == 2)
                        )
                        || (
                            b.ThirdSubmissionDueDate != null
                            && b.ThirdSubmissionDueDate < today
                            && !b.Submissions.Any(s => s.Number == 3)
                        )
                    )
                ),
                TrackingAlert.NoReviewer => query.Where(b =>
                    b.Status != BookletStatus.LevelConfirmed
                    && b.Status != BookletStatus.NotApproved
                    && b.Status != BookletStatus.ThirdSubmissionApproved
                    && b.Submissions.Any(s => s.Number == 1)
                    && !b.ReviewAssignments.Any(a =>
                        a.Status == ReviewAssignmentStatus.Pending
                        || a.Status == ReviewAssignmentStatus.Accepted
                    )
                ),
                TrackingAlert.NoAdvisor => query.Where(b =>
                    b.Status != BookletStatus.LevelConfirmed
                    && b.Status != BookletStatus.NotApproved
                    && !b.Advisories.Any(a => a.Status == AdvisoryStatus.Accepted)
                ),
                _ => query,
            };
        }

        return query;
    }

    private async Task<TrackingOptionsDto> LoadOptionsAsync(CancellationToken cancellationToken)
    {
        var scoutGroups = await db
            .ScoutGroups.AsNoTracking()
            .Where(g =>
                db.ScoutAffiliations.Any(a =>
                    a.ScoutGroupId == g.Id
                    && a.IsPrimary
                    && a.ValidUntil == null
                    && db.Booklets.Any(b => b.LeaderPersonId == a.PersonId)
                )
            )
            .OrderBy(g => g.Name)
            .ThenBy(g => g.Id)
            .Select(g => new ScoutGroupRow(g.Id, g.Name))
            .ToListAsync(cancellationToken);

        var advisors = await db
            .Persons.AsNoTracking()
            .Where(p =>
                db.Advisories.Any(a =>
                    a.AdvisorPersonId == p.Id && a.Status == AdvisoryStatus.Accepted
                )
            )
            .OrderBy(p => p.FirstLastName)
            .ThenBy(p => p.SecondLastName)
            .ThenBy(p => p.FirstName)
            .ThenBy(p => p.MiddleName)
            .ThenBy(p => p.Id)
            .Select(p => new PersonNameRow(
                p.Id,
                p.FirstName,
                p.MiddleName,
                p.FirstLastName,
                p.SecondLastName
            ))
            .ToListAsync(cancellationToken);

        var reviewers = await db
            .Persons.AsNoTracking()
            .Where(p =>
                db.ReviewAssignments.Any(a =>
                    a.ReviewerPersonId == p.Id
                    && (
                        a.Status == ReviewAssignmentStatus.Pending
                        || a.Status == ReviewAssignmentStatus.Accepted
                    )
                )
            )
            .OrderBy(p => p.FirstLastName)
            .ThenBy(p => p.SecondLastName)
            .ThenBy(p => p.FirstName)
            .ThenBy(p => p.MiddleName)
            .ThenBy(p => p.Id)
            .Select(p => new PersonNameRow(
                p.Id,
                p.FirstName,
                p.MiddleName,
                p.FirstLastName,
                p.SecondLastName
            ))
            .ToListAsync(cancellationToken);

        return new TrackingOptionsDto(
            scoutGroups.Select(g => new ScoutGroupDto(g.Id, g.Name)).ToArray(),
            advisors.Select(p => p.ToDto()).ToArray(),
            reviewers.Select(p => p.ToDto()).ToArray()
        );
    }

    private sealed record ScoutGroupRow(long Id, string Name);

    private sealed record PersonNameRow(
        long Id,
        string FirstName,
        string? MiddleName,
        string FirstLastName,
        string? SecondLastName
    )
    {
        public PersonRefDto ToDto() =>
            new(
                Id,
                string.Join(
                    " ",
                    new[] { FirstName, MiddleName, FirstLastName, SecondLastName }.Where(part =>
                        !string.IsNullOrWhiteSpace(part)
                    )
                )
            );
    }
}
