using DSC.Application.DTOs;
using DSC.Domain.ValueObjects;

namespace DSC.Application.Interfaces;

public interface ITrainingHistoryReadModel
{
    Task<TrainingHistoryLeaderDto?> FindLeaderAsync(
        long personId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Programaciones cursadas como Rover sin cuenta y sus listas de asistencia.</summary>
    Task<IReadOnlyList<RoverProgrammingDto>> ListRoverProgrammingsAsync(
        long personId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<TrainingHistoryModuleRow>> ListModulesAsync(
        long personId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sesiones no canceladas en las que la persona es disertante.</summary>
    Task<IReadOnlyList<TaughtSession>> ListTaughtSessionsAsync(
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

    /// <summary>
    /// Obligatorios usados en niveles vigentes. Van aparte porque su uso no impide volver a presentarlos.
    /// </summary>
    Task<IReadOnlyList<MandatoryModuleUse>> ListMandatoryModuleUsesAsync(
        long personId,
        CancellationToken cancellationToken = default
    );
}

public sealed record MandatoryModuleUse(long ModuleId, string LevelCode, DateOnly ConfirmedOn);

public sealed record TaughtSession(long ModuleId, string ModuleName, DateOnly Date);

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
