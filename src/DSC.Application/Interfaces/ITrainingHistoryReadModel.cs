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

    /// <summary>Nivel vigente en que se usó cada módulo voluntario; si son varios, el último confirmado.</summary>
    Task<IReadOnlyDictionary<long, VoluntaryModuleUseRow>> ListUsesAsync(
        long personId,
        CancellationToken cancellationToken = default
    );
}

public sealed record VoluntaryModuleUseRow(
    TrainingLevelId LevelId,
    string LevelCode,
    DateOnly ConfirmedOn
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
