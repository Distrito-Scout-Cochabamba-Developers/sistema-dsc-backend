using DSC.Application.DTOs;

namespace DSC.Application.Interfaces;

public interface ILeaderSearchQuery
{
    Task<IReadOnlyList<LeaderSearchResultDto>> SearchAsync(
        string term,
        int limit,
        CancellationToken cancellationToken = default
    );
}
