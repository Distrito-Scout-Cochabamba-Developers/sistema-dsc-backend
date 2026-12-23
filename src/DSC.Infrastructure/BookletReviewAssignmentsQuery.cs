using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure;

public sealed class BookletReviewAssignmentsQuery(ScoutDbContext db)
    : IBookletReviewAssignmentsQuery
{
    public async Task<IReadOnlyList<BookletReviewAssignmentDto>> ListByBookletAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    )
    {
        var assignments = await db
            .ReviewAssignments.AsNoTracking()
            .Where(a => a.BookletId == bookletId)
            .Include(a => a.Reviewer)
            .Include(a => a.Changes.OrderBy(c => c.ChangedAt).ThenBy(c => c.Id))
            .OrderBy(a => a.AssignedAt)
            .ThenBy(a => a.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        if (assignments.Count == 0)
            return [];

        var actorIds = assignments
            .SelectMany(a => a.Changes)
            .Where(c => c.ChangedByPersonId.HasValue)
            .Select(c => c.ChangedByPersonId!.Value)
            .Distinct()
            .ToArray();

        var actors =
            actorIds.Length == 0
                ? new Dictionary<long, PersonRefDto>()
                : (
                    await db
                        .Persons.AsNoTracking()
                        .Where(p => actorIds.Contains(p.Id))
                        .ToListAsync(cancellationToken)
                ).ToDictionary(p => p.Id, PersonRefDto.From);

        return assignments
            .Select(assignment => new BookletReviewAssignmentDto(
                assignment.Id,
                PersonRefDto.From(assignment.Reviewer),
                assignment.Status.ToCode(),
                assignment.AssignedAt,
                assignment
                    .Changes.OrderBy(c => c.ChangedAt)
                    .ThenBy(c => c.Id)
                    .Select(c => new ReviewAssignmentChangeDto(
                        c.Status.ToCode(),
                        c.ChangedByPersonId is { } actorId
                        && actors.TryGetValue(actorId, out var actor)
                            ? actor
                            : null,
                        c.ChangedAt,
                        c.Reason
                    ))
                    .ToArray()
            ))
            .ToArray();
    }
}
