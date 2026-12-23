namespace DSC.Application.DTOs;

public sealed record ReviewAssignmentChangeDto(
    string Status,
    PersonRefDto? ChangedBy,
    DateTime ChangedAt,
    string? Reason
);

public sealed record BookletReviewAssignmentDto(
    long Id,
    PersonRefDto Reviewer,
    string Status,
    DateTime AssignedAt,
    IReadOnlyList<ReviewAssignmentChangeDto> Changes
);

public sealed record BookletDetailDto(
    BookletDto Booklet,
    IReadOnlyList<SubmissionDto> Submissions,
    IReadOnlyList<AdvisoryDto> Advisories,
    IReadOnlyList<BookletReviewAssignmentDto> ReviewAssignments
);
