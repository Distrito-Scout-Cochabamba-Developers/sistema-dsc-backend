using DSC.Application.DTOs;

namespace DSC.Application.Interfaces;

/// <summary>Datos crudos del historial formativo; el cálculo (tipo, presentable, orden) es del handler.</summary>
public interface ITrainingHistoryReadModel
{
    Task<TrainingHistoryLeaderDto?> FindLeaderAsync(
        long personId,
        CancellationToken cancellationToken = default
    );

    /// <returns>Una fila por evaluación del sistema y otra por registro manual.</returns>
    Task<IReadOnlyList<TrainingHistoryModuleRow>> ListModulesAsync(
        long personId,
        CancellationToken cancellationToken = default
    );
}

/// <param name="MandatoryForLevelCodes">Niveles de las líneas del módulo cuyo requisito lo exige.</param>
/// <param name="RegisteredBy">Solo en registros manuales.</param>
public sealed record TrainingHistoryModuleRow(
    long ModuleId,
    string ModuleName,
    IReadOnlyList<string> LineCodes,
    IReadOnlyList<string> MandatoryForLevelCodes,
    bool Approved,
    DateOnly? ApprovalDate,
    PersonRefDto? RegisteredBy,
    long? CertificateFileId
);
