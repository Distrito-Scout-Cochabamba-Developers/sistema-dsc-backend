using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class ListMyReviewCommissionInvitationsQueryHandler(
    IReviewCommissionRepository repository,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public async Task<IReadOnlyList<ReviewCommissionMembershipDto>> HandleAsync(
        CancellationToken cancellationToken = default
    )
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        var invitations = await repository.ListAnswerableByPersonAsync(
            personId,
            clock.GetUtcNow().UtcDateTime,
            cancellationToken
        );
        return invitations.Select(ReviewCommissionMembershipMapping.ToDto).ToArray();
    }
}
