namespace DSC.Application.DTOs;

public sealed record TrackingCurrentSubmissionDto(
    long Id,
    int Number,
    int Version,
    string Status,
    DateTime SubmittedAt,
    int DaysSinceSubmission
);

public sealed record TrackingItemDto(
    long Id,
    PersonRefDto Leader,
    string LevelCode,
    string LevelName,
    BranchDto? Branch,
    ScoutGroupDto? ScoutGroup,
    PersonRefDto? Advisor,
    PersonRefDto? Reviewer,
    string Status,
    DateTime StartedAt,
    TrackingCurrentSubmissionDto? CurrentSubmission,
    BookletKeyDatesDto? KeyDates,
    IReadOnlyList<string> Alerts
);

public sealed record TrackingOptionsDto(
    IReadOnlyList<ScoutGroupDto> ScoutGroups,
    IReadOnlyList<PersonRefDto> Advisors,
    IReadOnlyList<PersonRefDto> Reviewers
);

/// <param name="ReviewDays">Días vigentes para revisar un envío; pasados estos, alerta REVIEW_OVERDUE.</param>
public sealed record BookletTrackingDto(
    IReadOnlyList<TrackingItemDto> Items,
    TrackingOptionsDto Options,
    int ReviewDays
);

public sealed record BookletTrackingQueryRequest(
    string? Status,
    string? LevelCode,
    string? BranchCode,
    long? ScoutGroupId,
    long? AdvisorPersonId,
    long? ReviewerPersonId,
    string? Alert
);
