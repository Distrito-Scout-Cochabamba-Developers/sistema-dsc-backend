namespace DSC.Application.Interfaces;

public interface IRoleHolderQuery
{
    /// <summary>Personas con cuenta activa y el rol vigente en la fecha indicada.</summary>
    Task<IReadOnlyList<long>> ListActivePersonIdsAsync(
        string roleCode,
        DateOnly asOf,
        CancellationToken cancellationToken
    );
}
