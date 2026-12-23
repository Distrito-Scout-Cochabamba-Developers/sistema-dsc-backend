using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class ListMyAdvisoriesQueryHandler(IAdvisoryRepository advisories, ICurrentUser currentUser)
{
    public async Task<IReadOnlyList<AdvisoryDto>> HandleAsync(
        CancellationToken cancellationToken = default
    )
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        var mine = await advisories.ListByAdvisorAsync(personId, cancellationToken);
        return mine.Select(AdvisoryDto.From).ToArray();
    }
}

public class ListAdvisoriesQueryHandler(IAdvisoryRepository advisories, BookletAccess access)
{
    public async Task<IReadOnlyList<AdvisoryDto>> HandleAsync(
        long? bookletId,
        CancellationToken cancellationToken = default
    )
    {
        access.EnsureSupervision();
        var all = await advisories.ListAsync(bookletId, cancellationToken);
        return all.Select(AdvisoryDto.From).ToArray();
    }
}
