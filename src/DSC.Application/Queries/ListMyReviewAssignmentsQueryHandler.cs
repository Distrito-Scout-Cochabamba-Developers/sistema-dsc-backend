using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class ListMyReviewAssignmentsQueryHandler(
    IReviewAssignmentRepository assignments,
    ICurrentUser currentUser
)
{
    public async Task<IReadOnlyList<ReviewAssignmentDto>> HandleAsync(
        CancellationToken cancellationToken = default
    )
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        var mine = await assignments.ListByReviewerAsync(personId, cancellationToken);
        return mine.Select(x => ReviewAssignmentDto.From(x, x.Booklet)).ToArray();
    }
}
