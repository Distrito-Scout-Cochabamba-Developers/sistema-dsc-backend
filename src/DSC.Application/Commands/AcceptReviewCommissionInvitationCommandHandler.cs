using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class AcceptReviewCommissionInvitationCommandHandler(
    IUnitOfWork unitOfWork,
    IReviewCommissionRepository repository,
    ILeaderTrainingLevelRepository levels,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public async Task<ReviewCommissionMembershipDto> HandleAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        var userId = currentUser.Id ?? throw new ResourceAccessDeniedException();
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();

        var accepted = await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var membership =
                    await repository.FindForUpdateAsync(id, ct)
                    ?? throw new ReviewCommissionInvitationNotFoundException();
                var isMember = membership.TryAccept(
                    personId,
                    userId,
                    await levels.ListByPersonAsync(personId, ct),
                    clock.GetUtcNow().UtcDateTime
                );
                await repository.SaveAsync(ct);
                if (!isMember)
                    return null;

                var loaded = await repository.FindByIdAsync(membership.Id, ct) ?? membership;
                return ReviewCommissionMembershipMapping.ToDto(loaded);
            },
            cancellationToken
        );
        // Con la transacción ya confirmada: lanzarla antes desharía la cancelación.
        return accepted ?? throw new ReviewCommissionInvitationCancelledException();
    }
}
