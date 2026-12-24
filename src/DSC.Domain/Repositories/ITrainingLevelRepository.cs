using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface ITrainingLevelRepository
{
    Task<IReadOnlyList<TrainingLevel>> ListAsync(CancellationToken cancellationToken);
    Task<TrainingLevel?> GetByCodeAsync(string code, CancellationToken cancellationToken);
    Task<TrainingLevel?> GetTrackedByCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>Niveles cuyo requisito incluye el módulo entre sus obligatorios elegibles.</summary>
    Task<IReadOnlyList<TrainingLevel>> ListRequiringModuleAsync(
        long moduleId,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<TrainingModule>> GetTrackedModulesByIdsAsync(
        IReadOnlyCollection<long> ids,
        CancellationToken cancellationToken
    );
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
