using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

/// <summary>Registros del historial de rama con grupo scout, rama y cargo cargados.</summary>
public interface IBranchHistoryRepository
{
    Task<IReadOnlyList<ScoutAffiliation>> ListByPersonAsync(
        long personId,
        CancellationToken cancellationToken
    );

    Task<ScoutAffiliation?> FindAsync(long id, CancellationToken cancellationToken);

    /// <summary>Persona a la que pertenece el registro, o null si no existe.</summary>
    Task<long?> FindPersonIdAsync(long id, CancellationToken cancellationToken);

    Task<ScoutGroup?> FindScoutGroupAsync(long id, CancellationToken cancellationToken);

    Task<Branch?> FindBranchByCodeAsync(string code, CancellationToken cancellationToken);

    Task<ScoutPosition?> FindScoutPositionAsync(short id, CancellationToken cancellationToken);

    void Add(ScoutAffiliation record);

    /// <exception cref="DSC.Domain.Exceptions.CurrentPrimaryBranchExistsException">
    /// Otra escritura concurrente dejó un segundo principal vigente.
    /// </exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
