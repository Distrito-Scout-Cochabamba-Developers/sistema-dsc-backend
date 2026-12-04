using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

/// <summary>Catálogos de solo lectura del historial de rama: grupos scout, ramas y cargos.</summary>
public interface IOrganizationCatalogRepository
{
    Task<IReadOnlyList<ScoutGroup>> ListActiveScoutGroupsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Branch>> ListBranchesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ScoutPosition>> ListScoutPositionsAsync(CancellationToken cancellationToken);
}
