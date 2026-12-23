using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class AcceptReviewCommissionInvitationCommandHandler(
    IUnitOfWork unitOfWork,
    IReviewCommissionRepository repository,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<ReviewCommissionMembershipDto> HandleAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        var userId = currentUser.Id ?? throw new ResourceAccessDeniedException();
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();

        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var membership =
                    await repository.FindForUpdateAsync(id, ct)
                    ?? throw new ReviewCommissionInvitationNotFoundException();
                membership.Accept(personId, userId, clock.GetUtcNow().UtcDateTime);
                await repository.SaveAsync(ct);

                var loaded = await repository.FindByIdAsync(membership.Id, ct) ?? membership;
                return ReviewCommissionMembershipMapping.ToDto(loaded);
            },
            cancellationToken
        );
    }
}
