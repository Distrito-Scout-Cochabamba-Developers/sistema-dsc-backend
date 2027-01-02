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

    /// <summary>Nivel otorgado a la persona, vigente o retirado; null si no existe o es de otra.</summary>
    Task<ScoutLeaderTrainingLevel?> FindByIdAsync(
        long personId,
        long id,
        CancellationToken cancellationToken
    );

    void Add(ScoutLeaderTrainingLevel level);

    void AddConfirmation(LevelConfirmation confirmation);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
