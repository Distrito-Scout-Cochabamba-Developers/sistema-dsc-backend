using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class BookletKeyDatesQuery(ScoutDbContext db) : IBookletKeyDatesQuery
{
    public async Task<IReadOnlyList<BookletKeyDates>> ListWithPendingDatesAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default
    )
    {
        var rows = await db
            .Booklets.AsNoTracking()
            .Where(x =>
                x.Status != BookletStatus.LevelConfirmed && x.Status != BookletStatus.NotApproved
            )
            .Where(x =>
                (x.CycleEndDate >= from && x.CycleEndDate <= to)
                || (
                    x.SecondSubmissionDueDate >= from
                    && x.SecondSubmissionDueDate <= to
                    && !x.Submissions.Any(s => s.Number == 2)
                )
                || (
                    x.ThirdSubmissionDueDate >= from
                    && x.ThirdSubmissionDueDate <= to
                    && !x.Submissions.Any(s => s.Number == 3)
                )
            )
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Leader,
                LevelCode = x.TrainingLevel.Code,
                AdvisorPersonId = x
                    .Advisories.Where(a => a.Status == AdvisoryStatus.Accepted)
                    .Select(a => (long?)a.AdvisorPersonId)
                    .FirstOrDefault(),
                // Las cuatro fechas se guardan juntas (ck_booklet_first_submission).
                Start = x.PracticeStartDate!.Value,
                CycleEnd = x.CycleEndDate!.Value,
                Second = x.SecondSubmissionDueDate!.Value,
                Third = x.ThirdSubmissionDueDate!.Value,
                SecondMade = x.Submissions.Any(s => s.Number == 2),
                ThirdMade = x.Submissions.Any(s => s.Number == 3),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(x => new BookletKeyDates(
                x.Id,
                x.Leader,
                x.LevelCode,
                x.AdvisorPersonId,
                new KeyDates(x.Start, x.CycleEnd, x.Second, x.Third),
                x.SecondMade,
                x.ThirdMade
            ))
            .ToArray();
    }
}
