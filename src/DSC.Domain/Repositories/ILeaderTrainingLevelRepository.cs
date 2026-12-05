using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface ILeaderTrainingLevelRepository
{
    Task<bool> LeaderExistsAsync(long personId, CancellationToken cancellationToken);

    /// <returns>Vigentes y retirados, con nivel, línea, otorgante y quién retiró; vigentes primero y luego por fecha de obtención descendente.</returns>
    Task<IReadOnlyList<ScoutLeaderTrainingLevel>> ListByPersonAsync(
        long personId,
        CancellationToken cancellationToken
    );
}
