using DSC.Application.DTOs;

namespace DSC.Application.Interfaces;

public interface IReviewCommissionCandidateQuery
{
    Task<IReadOnlyList<ReviewCommissionCandidateDto>> ListAsync(
        string? search,
        DateTime nowUtc,
        CancellationToken cancellationToken = default
    );
}
