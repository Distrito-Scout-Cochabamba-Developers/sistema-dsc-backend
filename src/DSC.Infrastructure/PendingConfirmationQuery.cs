using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class PendingConfirmationQuery(ScoutDbContext db) : IPendingConfirmationQuery
{
    public async Task<IReadOnlyList<PendingConfirmationDto>> ListAsync(
        CancellationToken cancellationToken = default
    )
    {
        var thirds = await db
            .Submissions.AsNoTracking()
            .Where(x =>
                x.Booklet.Status == BookletStatus.ThirdSubmissionApproved
                && x.Number == SubmissionSlot.LastNumber
                && x.Status == SubmissionStatus.Approved
            )
            .Include(x => x.Booklet.Leader)
            .Include(x => x.Booklet.TrainingLevel)
            .Include(x => x.Booklet.Branch)
            .Include(x => x.Booklet.Advisories.Where(a => a.Status == AdvisoryStatus.Accepted))
                .ThenInclude(a => a.Advisor)
            .Include(x => x.Review)
            .Include(x => x.ModuleCheck!.Modules)
            .OrderBy(x => x.Review!.FinishedAt)
            .ThenBy(x => x.BookletId)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        var leaderIds = thirds.Select(x => x.Booklet.LeaderPersonId).Distinct().ToArray();
        var groups = await db
            .ScoutAffiliations.AsNoTracking()
            .Where(a => leaderIds.Contains(a.PersonId) && a.IsPrimary && a.ValidUntil == null)
            .Select(a => new { a.PersonId, a.ScoutGroup.Name })
            .ToDictionaryAsync(a => a.PersonId, a => a.Name, cancellationToken);

        return [.. thirds.Select(ToDto)];

        PendingConfirmationDto ToDto(Submission third)
        {
            var booklet = third.Booklet;
            return new PendingConfirmationDto(
                booklet.Id,
                PersonRefDto.From(booklet.Leader),
                booklet.TrainingLevel.Code,
                booklet.TrainingLevel.Name,
                booklet.Branch is { } branch ? new BranchDto(branch.Code, branch.Name) : null,
                groups.GetValueOrDefault(booklet.LeaderPersonId),
                booklet.Advisories.SingleOrDefault() is { } advisory
                    ? PersonRefDto.From(advisory.Advisor)
                    : null,
                third.Review!.FinishedAt,
                ModuleCheckDto.From(booklet.TrainingLevel.Code, third.ModuleCheck!)
            );
        }
    }
}
