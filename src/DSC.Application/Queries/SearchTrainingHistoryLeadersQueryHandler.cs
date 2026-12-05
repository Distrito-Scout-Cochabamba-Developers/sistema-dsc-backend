using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Queries;

public record class SearchTrainingHistoryLeadersQuery(string? Search, int? Limit);

public sealed class LeaderSearchTooShortException(int minLength)
    : RequestValidationException(
        $"La búsqueda de dirigentes requiere al menos {minLength} caracteres."
    );

public class SearchTrainingHistoryLeadersQueryHandler(
    ILeaderSearchQuery leaders,
    ICurrentUser currentUser
)
{
    public const int MinSearchLength = 3;
    public const int DefaultLimit = 10;
    public const int MaxLimit = 50;

    public Task<IReadOnlyList<LeaderSearchResultDto>> HandleAsync(
        SearchTrainingHistoryLeadersQuery query,
        CancellationToken cancellationToken = default
    )
    {
        if (!TrainingHistoryReadRoles.All.Any(currentUser.IsInRole))
            throw new ResourceAccessDeniedException();
        var term = query.Search?.Trim() ?? string.Empty;
        if (term.Length < MinSearchLength)
            throw new LeaderSearchTooShortException(MinSearchLength);
        var limit = Math.Clamp(query.Limit ?? DefaultLimit, 1, MaxLimit);
        return leaders.SearchAsync(term, limit, cancellationToken);
    }
}
