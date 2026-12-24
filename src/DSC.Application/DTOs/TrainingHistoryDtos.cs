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

/// <param name="PresentableToday">Orientación general; la elegibilidad para un nivel la da el cotejo.</param>
/// <param name="ReservedForLevelCode">
/// Nivel del cuadernillo activo cuyo último tercer envío incluye el módulo como voluntario.
/// </param>
public record class TrainingHistoryModuleDto(
    long ModuleId,
    string ModuleName,
    IReadOnlyList<string> LineCodes,
    string Kind,
    IReadOnlyList<string> MandatoryForLevelCodes,
    bool Approved,
    DateOnly? ApprovalDate,
    bool PresentableToday,
    UsedInLevelDto? UsedInLevel,
    string? ReservedForLevelCode,
    string Origin,
    PersonRefDto? RegisteredBy,
    long? CertificateFileId
);
