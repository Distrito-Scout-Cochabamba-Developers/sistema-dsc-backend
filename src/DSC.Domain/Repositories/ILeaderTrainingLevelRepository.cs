using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface ILeaderTrainingLevelRepository
{
    Task<bool> LeaderExistsAsync(long personId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ScoutLeaderTrainingLevel>> ListByPersonAsync(
        long personId,
        CancellationToken cancellationToken
    );
}
