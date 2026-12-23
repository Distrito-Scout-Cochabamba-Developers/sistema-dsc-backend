using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.Interfaces;

public sealed record BookletTrackingFilter(
    BookletStatus? Status,
    string? LevelCode,
    string? BranchCode,
    long? ScoutGroupId,
    long? AdvisorPersonId,
    long? ReviewerPersonId,
    TrackingAlert? Alert
);

public sealed record BookletTrackingRow(
    long Id,
    PersonRefDto Leader,
    string LevelCode,
    string LevelName,
    BranchDto? Branch,
    ScoutGroupDto? ScoutGroup,
    PersonRefDto? Advisor,
    PersonRefDto? Reviewer,
    BookletStatus Status,
    DateTime StartedAt,
    Submission? CurrentSubmission,
    bool HasFirstSubmission,
    DateOnly? PracticeStartDate,
    DateOnly? CycleEndDate,
    DateOnly? SecondSubmissionDueDate,
    DateOnly? ThirdSubmissionDueDate,
    DateTime? SecondSubmissionFirstSubmittedAt,
    DateTime? ThirdSubmissionFirstSubmittedAt
);

public sealed record BookletTrackingSnapshot(
    IReadOnlyList<BookletTrackingRow> Rows,
    TrackingOptionsDto Options
);

/// <summary>Consulta de lectura del panel de seguimiento: filtra en la base sin consultas por cuadernillo.</summary>
public interface IBookletTrackingQuery
{
    Task<BookletTrackingSnapshot> QueryAsync(
        BookletTrackingFilter filter,
        DateOnly today,
        int reviewDays,
        CancellationToken cancellationToken = default
    );
}
