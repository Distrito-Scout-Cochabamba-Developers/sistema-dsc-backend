using DSC.Application.DTOs;

namespace DSC.Application.Interfaces;

/// <summary>Dirigentes (con o sin cuenta) por prefijo de Carnet de Identidad o por nombre.</summary>
public interface ILeaderSearchQuery
{
    /// <param name="term">Texto ya recortado.</param>
    Task<IReadOnlyList<LeaderSearchResultDto>> SearchAsync(
        string term,
        int limit,
        CancellationToken cancellationToken = default
    );
}
