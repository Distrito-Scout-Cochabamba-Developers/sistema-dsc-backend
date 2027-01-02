namespace DSC.Application.DTOs;

public record class LeaderTrainingLevelDto(
    long Id,
    string LevelCode,
    string LevelName,
    string LineCode,
    DateOnly GrantedOn,
    DateTime GrantedAt,
    string Origin,
    PersonRefDto GrantedBy,
    long? CertificateFileId,
    bool Current,
    TrainingLevelWithdrawalDto? Withdrawal
);

public record class RegisterTrainingLevelDto(
    string? LevelCode,
    DateOnly? GrantedOn,
    long? CertificateFileId
);

public record class TrainingLevelWithdrawalDto(
    string Reason,
    DateTime WithdrawnAt,
    PersonRefDto WithdrawnBy
);

public record class WithdrawTrainingLevelDto(string? Reason);

public record class TrainingAdvisorEligibilityDto(
    long PersonId,
    bool Eligible,
    IReadOnlyList<string> MissingLevelCodes
);
