using DSC.Domain.Entities;
using DSC.Domain.ValueObjects;

namespace DSC.Domain.Repositories;

public interface ILeaderTrainingLevelRepository
{
    Task<IReadOnlyList<ScoutLeaderTrainingLevel>> ListByPersonAsync(
        long personId,
        CancellationToken cancellationToken
    );

    /// <summary>Nivel vigente de la persona, o null si no lo tiene. Se guarda lo que se modifique.</summary>
    Task<ScoutLeaderTrainingLevel?> FindCurrentAsync(
        long personId,
        TrainingLevelId levelId,
        CancellationToken cancellationToken
    );

    /// <summary>Módulos voluntarios ya usados en ese nivel otorgado.</summary>
    Task<IReadOnlyCollection<long>> ListUsedModuleIdsAsync(
        long grantedLevelId,
        CancellationToken cancellationToken
    );

    void Add(ScoutLeaderTrainingLevel level);

    void AddUse(VoluntaryModuleUse use);
}
