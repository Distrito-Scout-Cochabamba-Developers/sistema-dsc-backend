using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class BookletKeyDatesQuery(ScoutDbContext db) : IBookletKeyDatesQuery
{
    public async Task<IReadOnlyList<long>> ListIdsWithPendingDatesAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default
    ) =>
        await db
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
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
}
