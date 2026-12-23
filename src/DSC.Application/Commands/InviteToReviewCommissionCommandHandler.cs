using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.ReviewCommission;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class InviteToReviewCommissionCommandHandler(
    IUnitOfWork unitOfWork,
    IScoutLeaderRepository scoutLeaderRepository,
    ILeaderTrainingLevelRepository trainingLevelRepository,
    IReviewCommissionRepository reviewCommissionRepository,
    INotificationPublisher notificationPublisher,
    ICurrentUser currentUser,
    TimeProvider clock,
    ReviewCommissionOptions options
)
{
    private const string InvitationLink = "/formacion/comision-revisora/invitacion";

    public Task<ReviewCommissionMembershipDto> HandleAsync(
        InviteToReviewCommissionDto request,
        CancellationToken cancellationToken = default
    )
    {
        var inviterUserId = currentUser.Id ?? throw new ResourceAccessDeniedException();
        if (request.PersonId <= 0)
            throw new RequestValidationException("El identificador del dirigente es obligatorio.");

        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (!await scoutLeaderRepository.LeaderExistsAsync(request.PersonId, ct))
                    throw new ReviewCommissionInviteeNotEligibleException();

                var levels = await trainingLevelRepository.ListByPersonAsync(request.PersonId, ct);
                var history = await reviewCommissionRepository.ListByPersonForUpdateAsync(
                    request.PersonId,
                    ct
                );
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var membership = ReviewCommissionMembership.Invite(
                    request.PersonId,
                    levels,
                    history,
                    inviterUserId,
                    nowUtc,
                    options.InvitationValidity
                );
                await reviewCommissionRepository.AddAsync(membership, ct);

                await notificationPublisher.PublishAsync(
                    new NotificationMessage(
                        NotificationTypes.CommissionInvitation,
                        "Fuiste invitado a formar parte de la Comisión Revisora.",
                        InvitationLink,
                        $"review-commission:invitation:{membership.Id}"
                    ),
                    [membership.PersonId],
                    ct
                );

                var loaded =
                    await reviewCommissionRepository.FindByIdAsync(membership.Id, ct) ?? membership;
                return ReviewCommissionMembershipMapping.ToDto(loaded);
            },
            cancellationToken
        );
    }
}
