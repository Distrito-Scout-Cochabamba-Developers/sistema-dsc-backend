using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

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
        var preferences = new ReviewerPreferences(
            await candidates.GetCurrentScoutGroupIdAsync(booklet.LeaderPersonId, ct),
            booklet.Branch!.Code
        );
        return (await candidates.ListDetailsAsync(ct))
            .Where(c => booklet.CanAssignManually(c.Candidate.PersonId))
            .Select(c => new ReviewerCandidateDto(
                c.Candidate.PersonId,
                c.FullName,
                c.ScoutGroup,
                c.Candidate.ActiveReviews,
                preferences.IsSameScoutGroup(c.Candidate),
                preferences.HasLedBranch(c.Candidate)
            ))
            .OrderBy(c => c.FullName)
            .ThenBy(c => c.PersonId)
            .ToArray();
    }
}
