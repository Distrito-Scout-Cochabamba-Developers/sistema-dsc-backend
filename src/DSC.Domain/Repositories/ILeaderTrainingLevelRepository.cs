using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface ILeaderTrainingLevelRepository
{
    Task<IReadOnlyList<ScoutLeaderTrainingLevel>> ListByPersonAsync(
        long personId,
        CancellationToken cancellationToken
    );
}
