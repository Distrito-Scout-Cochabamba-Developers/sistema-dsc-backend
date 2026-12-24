using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;

namespace DSC.Application.DTOs;

/// <summary>Cuerpo para iniciar un cuadernillo o elegir otro Asesor Personal de Formación.</summary>
public record class ChooseAdvisorDto(long? AdvisorPersonId);

public record class TerminateAdvisoryDto(string? Reason);

public record class AdvisoryChangeDto(
    string Status,
    PersonRefDto ChangedBy,
    DateTime ChangedAt,
    string? Reason
);

/// <param name="Changes">Historial en orden cronológico, desde la solicitud.</param>
public record class AdvisoryDto(
    long Id,
    long BookletId,
    string BookletStatus,
    PersonRefDto Leader,
    PersonRefDto Advisor,
    string LevelCode,
    string Status,
    DateTime RequestedAt,
    IReadOnlyList<AdvisoryChangeDto> Changes
)
{
    public static AdvisoryDto From(Advisory advisory) =>
        new(
            advisory.Id,
            advisory.BookletId,
            advisory.Booklet.Status.ToCode(),
            PersonRefDto.From(advisory.Booklet.Leader),
            PersonRefDto.From(advisory.Advisor),
            advisory.Booklet.TrainingLevel.Code,
            advisory.Status.ToCode(),
            advisory.RequestedAt,
            advisory
                .Changes.OrderBy(change => change.ChangedAt)
                .ThenBy(change => change.Id)
                .Select(change => new AdvisoryChangeDto(
                    change.Status.ToCode(),
                    PersonRefDto.From(change.ChangedBy),
                    change.ChangedAt,
                    change.Reason
                ))
                .ToArray()
        );
}

/// <summary>Asesoría vista por su asesor, con el envío que le toca hacer.</summary>
public record class MyAdvisoryDto : AdvisoryDto
{
    /// <summary>Envío que puede hacer ahora, o null si no hay ninguno.</summary>
    public NextSubmissionDto? NextSubmission { get; }

    /// <summary>Qué impide hacer el envío que sigue, o null si nada lo impide.</summary>
    public string? SubmissionBlocker { get; }

    private MyAdvisoryDto(
        AdvisoryDto advisory,
        NextSubmissionDto? nextSubmission,
        string? submissionBlocker
    )
        : base(advisory)
    {
        NextSubmission = nextSubmission;
        SubmissionBlocker = submissionBlocker;
    }

    public static MyAdvisoryDto From(Advisory advisory, string? leaderBranchCode) =>
        new(
            From(advisory),
            NextSubmissionDto.From(advisory.NextSubmission(leaderBranchCode)),
            advisory.FindSubmissionBlocker(leaderBranchCode)?.ToCode()
        );
}

/// <param name="Overdue">Venció sin cumplirse a tiempo; sigue en true aunque se haya entregado después.</param>
public record class KeyDateDto(DateOnly Date, string Status, bool Overdue);

public record class BookletKeyDatesDto(
    DateOnly StartDate,
    KeyDateDto CycleEnd,
    KeyDateDto SecondSubmission,
    KeyDateDto ThirdSubmission
)
{
    public static BookletKeyDatesDto From(
        KeyDates dates,
        DateOnly? secondSubmissionFirstOn,
        DateOnly? thirdSubmissionFirstOn,
        DateOnly today,
        int dueSoonDays
    )
    {
        return new BookletKeyDatesDto(
            dates.StartDate,
            ToDto(KeyDateProgress.ForCycleEnd(dates.CycleEnd, today, dueSoonDays)),
            ToDto(
                KeyDateProgress.ForSubmission(
                    dates.SecondSubmission,
                    secondSubmissionFirstOn,
                    today,
                    dueSoonDays
                )
            ),
            ToDto(
                KeyDateProgress.ForSubmission(
                    dates.ThirdSubmission,
                    thirdSubmissionFirstOn,
                    today,
                    dueSoonDays
                )
            )
        );

        static KeyDateDto ToDto(KeyDateProgress progress) =>
            new(progress.Date, progress.Status.ToCode(), progress.IsOverdue);
    }
}

/// <param name="RoversDeadlineMeeting">Solo cuando aún no se conoce la rama.</param>
public record class DeadlineRulesDto(
    int DeadlineMeeting,
    int? RoversDeadlineMeeting,
    int MeetingsPerCycle,
    int Cycles,
    int SecondSubmissionDays,
    int ThirdSubmissionYears
);

/// <param name="Available">Siempre true: los tres envíos se hacen en el sistema.</param>
public record class NextSubmissionDto(int Number, int Version, bool Available)
{
    public static NextSubmissionDto? From(SubmissionSlot? slot) =>
        slot is { } next ? new(next.Number, next.Version, Available: true) : null;
}

public record class BookletSubmissionDto(int Number, int Version, string Status);

/// <param name="Branch">Rama confirmada en el primer envío.</param>
/// <param name="Advisory">Solicitud o vínculo más reciente, en cualquier estado.</param>
/// <param name="Reviewer">Revisor vigente, aunque todavía no haya aceptado.</param>
/// <param name="NextSubmission">Envío que sigue, aunque algo impida hacerlo todavía.</param>
/// <param name="SubmissionBlocker">Qué impide hacer el envío que sigue, o null si nada lo impide.</param>
public record class BookletDto(
    long Id,
    PersonRefDto Leader,
    string LevelCode,
    string LevelName,
    string Status,
    DateTime StartedAt,
    BranchDto? Branch,
    BranchDto? LeaderCurrentBranch,
    bool BranchUpdatePending,
    AdvisoryDto? Advisory,
    PersonRefDto? Reviewer,
    DeadlineRulesDto DeadlineRules,
    BookletKeyDatesDto? KeyDates,
    NextSubmissionDto? NextSubmission,
    string? SubmissionBlocker,
    IReadOnlyList<BookletSubmissionDto> Submissions,
    BookletClosureDto? Closure
);

public record BookletClosureDto(
    string Status,
    string? Reason,
    PersonRefDto ClosedBy,
    DateTime ClosedAt
);

public record MarkNotApprovedDto(string Reason);

public record AssignReviewerDto(long ReviewerPersonId, string Reason, long? ExpectedAssignmentId);

public record ReviewerCandidateDto(
    long PersonId,
    string FullName,
    string? ScoutGroup,
    int ActiveReviews,
    bool SameScoutGroup,
    bool LedBranch
);

public record class BookletStartDto(
    bool CanStart,
    string? LevelCode,
    string? LevelName,
    string? BlockedReason
);

public record class MyBookletsDto(BookletStartDto Start, IReadOnlyList<BookletDto> Booklets);
