using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class GetMyBranchHistoryQueryHandler(
    IBranchHistoryRepository repository,
    ILeaderBranchQuery branches,
    ICurrentUser currentUser
)
{
    public async Task<BranchHistoryDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return BranchHistoryDto.From(
            await branches.GetCurrentBranchAsync(personId, cancellationToken),
            await repository.ListByPersonAsync(personId, cancellationToken)
        );
    }
}
