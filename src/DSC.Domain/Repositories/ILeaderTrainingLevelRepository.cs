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

    /// <summary>Como <see cref="FindByIdAsync"/>, solo para lectura y con nivel, línea y personas cargados.</summary>
    Task<ScoutLeaderTrainingLevel?> FindWithDetailsAsync(
        long personId,
        long id,
        CancellationToken cancellationToken
    );

    void Add(ScoutLeaderTrainingLevel level);

    void AddConfirmation(LevelConfirmation confirmation);

    /// <returns>El <c>personId</c> del dirigente cuyo nivel usa el certificado, o nulo si no está vinculado.</returns>
    Task<long?> FindOwnerByCertificateAsync(long fileId, CancellationToken cancellationToken);

    /// <exception cref="DSC.Domain.Exceptions.TrainingLevelAlreadyGrantedException">409</exception>
    /// <exception cref="DSC.Domain.Exceptions.TrainingLevelCertificateAlreadyUsedException">409</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
