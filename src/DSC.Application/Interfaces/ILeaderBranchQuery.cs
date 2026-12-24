using DSC.Application.DTOs;

namespace DSC.Application.Interfaces;

/// <summary>Ramas de un dirigente según su historial de rama.</summary>
public interface ILeaderBranchQuery
{
    /// <summary>Rama del registro principal vigente, o null si no tiene uno.</summary>
    Task<BranchDto?> GetCurrentBranchAsync(
        long personId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Rama actual de cada persona; quien no tiene una no aparece.</summary>
    Task<IReadOnlyDictionary<long, BranchDto>> GetCurrentBranchesAsync(
        IReadOnlyCollection<long> personIds,
        CancellationToken cancellationToken = default
    );

    /// <summary>Ramas distintas de sus registros cerrados, de Lobatos a Rovers.</summary>
    Task<IReadOnlyList<BranchDto>> GetPastBranchesAsync(
        long personId,
        CancellationToken cancellationToken = default
    );
}
