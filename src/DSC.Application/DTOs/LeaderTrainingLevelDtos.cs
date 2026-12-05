namespace DSC.Application.DTOs;

public record class LeaderTrainingLevelDto(
    string LevelCode,
    string LevelName,
    string LineCode,
    DateOnly GrantedOn,
    string Origin,
    PersonRefDto GrantedBy,
    long? CertificateFileId,
    bool Current,
    TrainingLevelWithdrawalDto? Withdrawal
);

public record class TrainingLevelWithdrawalDto(
    string Reason,
    DateTime WithdrawnAt,
    PersonRefDto WithdrawnBy
);

public record class TrainingAdvisorEligibilityDto(
    long PersonId,
    bool Eligible,
    IReadOnlyList<string> MissingLevelCodes
);
