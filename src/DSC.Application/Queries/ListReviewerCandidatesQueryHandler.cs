using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class ListReviewerCandidatesQueryHandler(
    IBookletRepository booklets,
    IReviewerCandidateQuery candidates,
    ICurrentUser user
)
{
    public async Task<IReadOnlyList<ReviewerCandidateDto>> HandleAsync(
        long id,
        CancellationToken ct
    )
    {
        user.RequireTrainingManager();
        var booklet = await booklets.FindByIdAsync(id, ct) ?? throw new BookletNotFoundException();
        booklet.EnsureReassignable();
        var group = await candidates.GetCurrentScoutGroupIdAsync(booklet.LeaderPersonId, ct);
        return (await candidates.ListAsync(ct))
            .Where(c => booklet.CanAssignManually(c.PersonId))
            .Select(c => new ReviewerCandidateDto(
                c.PersonId,
                c.FullName,
                c.ScoutGroup,
                c.ActiveReviews,
                group.HasValue && group == c.ScoutGroupId,
                c.LedBranchCodes.Contains(booklet.Branch!.Code)
            ))
            .OrderBy(c => c.FullName)
            .ThenBy(c => c.PersonId)
            .ToArray();
    }
}
