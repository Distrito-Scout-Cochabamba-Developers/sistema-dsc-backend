using DSC.Application.DTOs;

namespace DSC.Application.Interfaces;

public interface IEligibleTrainingAdvisorQuery
{
    Task<IReadOnlyList<EligibleTrainingAdvisorDto>> ListAsync(
        long excludePersonId,
        string? search,
        CancellationToken cancellationToken = default
    );

    Task<bool> IsEligibleAsync(long personId, CancellationToken cancellationToken = default);
}
