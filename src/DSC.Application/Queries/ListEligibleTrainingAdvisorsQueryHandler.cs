using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Queries;

public class ListEligibleTrainingAdvisorsQueryHandler(
    IEligibleTrainingAdvisorQuery query,
    ICurrentUser currentUser
)
{
    public Task<IReadOnlyList<EligibleTrainingAdvisorDto>> HandleAsync(
        string? search,
        CancellationToken cancellationToken = default
    )
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        return query.ListAsync(personId, normalizedSearch, cancellationToken);
    }
}
