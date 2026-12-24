using DSC.Application.DTOs;
using DSC.Domain.ValueObjects;

namespace DSC.Application.Interfaces;

public interface ITrainingHistoryReadModel
{
    Task<TrainingHistoryLeaderDto?> FindLeaderAsync(
        long personId,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<TrainingHistoryModuleRow>> ListModulesAsync(
        long personId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Voluntarios usados en niveles vigentes o reservados por el último tercer envío de un cuadernillo activo.
    /// </summary>
    Task<IReadOnlyList<UsedOrReservedModule>> ListUsedOrReservedModulesAsync(
        long personId,
        CancellationToken cancellationToken = default
    );
}

/// <param name="ConfirmedOn">Fecha de la confirmación de nivel; null si el módulo solo está reservado.</param>
public sealed record UsedOrReservedModule(
    long ModuleId,
    TrainingLevelId LevelId,
    string LevelCode,
    DateOnly? ConfirmedOn
);

public sealed record TrainingHistoryModuleRow(
    long ModuleId,
    string ModuleName,
    IReadOnlyList<string> LineCodes,
    IReadOnlyList<string> MandatoryForLevelCodes,
    DateOnly? ApprovalDate,
    PersonRefDto? RegisteredBy,
    long? CertificateFileId
)
{
    public bool Approved => ApprovalDate is not null;
}
