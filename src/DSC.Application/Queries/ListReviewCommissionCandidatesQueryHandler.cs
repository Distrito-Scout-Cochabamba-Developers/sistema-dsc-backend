using DSC.Application.DTOs;
using DSC.Application.Interfaces;

namespace DSC.Application.Queries;

public class ListReviewCommissionCandidatesQueryHandler(
    IReviewCommissionCandidateQuery query,
    TimeProvider clock
)
{
    public Task<IReadOnlyList<ReviewCommissionCandidateDto>> HandleAsync(
        string? search,
        CancellationToken cancellationToken = default
    )
    {
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        return query.ListAsync(normalizedSearch, clock.GetUtcNow().UtcDateTime, cancellationToken);
    }
}
