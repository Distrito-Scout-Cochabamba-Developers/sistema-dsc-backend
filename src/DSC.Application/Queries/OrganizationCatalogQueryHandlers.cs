using DSC.Application.DTOs;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

/// <summary>Grupos scout activos, ordenados por nombre.</summary>
public class ListScoutGroupsQueryHandler(IOrganizationCatalogRepository repository)
{
    public async Task<IReadOnlyList<ScoutGroupDto>> HandleAsync(
        CancellationToken cancellationToken = default
    ) =>
        (await repository.ListActiveScoutGroupsAsync(cancellationToken))
            .Select(group => new ScoutGroupDto(group.Id, group.Name))
            .ToArray();
}

/// <summary>Ramas en orden de progresión (Lobatos a Rovers).</summary>
public class ListBranchesQueryHandler(IOrganizationCatalogRepository repository)
{
    public async Task<IReadOnlyList<BranchDto>> HandleAsync(
        CancellationToken cancellationToken = default
    ) =>
        (await repository.ListBranchesAsync(cancellationToken))
            .Select(branch => new BranchDto(branch.Code, branch.Name))
            .ToArray();
}

/// <summary>Cargos en el orden del catálogo.</summary>
public class ListScoutPositionsQueryHandler(IOrganizationCatalogRepository repository)
{
    public async Task<IReadOnlyList<ScoutPositionDto>> HandleAsync(
        CancellationToken cancellationToken = default
    ) =>
        (await repository.ListScoutPositionsAsync(cancellationToken))
            .Select(position => new ScoutPositionDto(
                position.Id,
                position.Name,
                position.Description
            ))
            .ToArray();
}
