namespace DSC.Application.Interfaces;

public sealed record CatalogSummary(
    int TrainingLines,
    int Branches,
    int Roles,
    int ScoutGroups,
    int Persons
);

public interface IDatabaseHealthQuery
{
    string? Provider { get; }

    Task<bool> CanConnectAsync(CancellationToken cancellationToken = default);

    Task<CatalogSummary> CountCatalogsAsync(CancellationToken cancellationToken = default);
}
