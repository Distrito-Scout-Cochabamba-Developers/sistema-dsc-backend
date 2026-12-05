using DSC.Application.DTOs;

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
}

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
