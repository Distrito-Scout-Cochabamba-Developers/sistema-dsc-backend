using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

/// <summary>El dirigente elige otro asesor tras un rechazo o el fin del vínculo.</summary>
public class RequestAdvisoryCommandHandler(
    IBookletRepository booklets,
    IAdvisoryRepository advisories,
    AdvisoryRequester requester,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public Task<AdvisoryDto> HandleAsync(
        long bookletId,
        ChooseAdvisorDto? request,
        CancellationToken cancellationToken = default
    )
    {
        var leaderId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var booklet =
                    await booklets.FindByIdForUpdateAsync(bookletId, ct)
                    ?? throw new BookletNotFoundException();
                if (booklet.LeaderPersonId != leaderId)
                    throw new ResourceAccessDeniedException();
                var advisorId = await requester.EnsureEligibleAsync(
                    request?.AdvisorPersonId,
                    leaderId,
                    ct
                );

                var advisory = Advisory.Request(booklet, advisorId, clock.GetUtcNow().UtcDateTime);
                advisories.Add(advisory);
                await advisories.SaveChangesAsync(ct);

                return AdvisoryDto.From(await requester.NotifyAsync(advisory.Id, ct));
            },
            cancellationToken
        );
    }
}
