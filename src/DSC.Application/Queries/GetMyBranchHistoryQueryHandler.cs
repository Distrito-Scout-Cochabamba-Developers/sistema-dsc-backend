using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class GetMyBranchHistoryQueryHandler(
    IBranchHistoryRepository repository,
    ICurrentUser currentUser
)
{
    public async Task<BranchHistoryDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return BranchHistoryDto.From(
            await repository.ListByPersonAsync(personId, cancellationToken)
        );
    }
}
