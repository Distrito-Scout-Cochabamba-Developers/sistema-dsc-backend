namespace DSC.Application.DTOs;

public record class TrainingHistoryDto(
    TrainingHistoryLeaderDto Leader,
    DateOnly AsOf,
    IReadOnlyList<TrainingHistoryLevelDto> Levels,
    IReadOnlyList<TrainingHistoryModuleDto> Modules
);

public record class TrainingHistoryLeaderDto(long PersonId, string FullName, string Ci);

public record class TrainingHistoryLevelDto(
    string LevelCode,
    string LevelName,
    string LineCode,
    DateOnly GrantedOn,
    string Origin,
    PersonRefDto GrantedBy
);

public record class UsedInLevelDto(string LevelCode, DateOnly ConfirmedOn);

public record class TrainingHistoryModuleDto(
    long ModuleId,
    string ModuleCode,
    string ModuleName,
    IReadOnlyList<string> LineCodes,
    string Kind,
    IReadOnlyList<string> MandatoryForLevelCodes,
    bool Approved,
    DateOnly? ApprovalDate,
    bool PresentableToday,
    UsedInLevelDto? UsedInLevel,
    string Origin,
    PersonRefDto? RegisteredBy,
    long? CertificateFileId
);
