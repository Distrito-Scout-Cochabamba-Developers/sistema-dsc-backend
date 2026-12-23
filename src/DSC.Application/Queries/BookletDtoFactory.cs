using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;

namespace DSC.Application.Queries;

/// <summary>Arma el cuadernillo que ve el usuario, sin autorización: quien la reutilice valida el acceso.</summary>
public class BookletDtoFactory(ILeaderBranchQuery branches, KeyDateRules rules, TimeProvider clock)
{
    public async Task<BookletDto> CreateAsync(
        Booklet booklet,
        CancellationToken cancellationToken = default
    ) =>
        Create(
            booklet,
            await branches.GetCurrentBranchAsync(booklet.LeaderPersonId, cancellationToken)
        );

    /// <param name="booklets">Cuadernillos del mismo dirigente.</param>
    public async Task<IReadOnlyList<BookletDto>> CreateForLeaderAsync(
        long leaderPersonId,
        IReadOnlyList<Booklet> booklets,
        CancellationToken cancellationToken = default
    )
    {
        if (booklets.Count == 0)
            return [];
        var currentBranch = await branches.GetCurrentBranchAsync(leaderPersonId, cancellationToken);
        return booklets.Select(booklet => Create(booklet, currentBranch)).ToArray();
    }

    private BookletDto Create(Booklet booklet, BranchDto? leaderCurrentBranch)
    {
        var levelCode = booklet.TrainingLevel.Code;
        var advisory = booklet
            .Advisories.OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefault();

        return new BookletDto(
            booklet.Id,
            PersonRefDto.From(booklet.Leader),
            levelCode,
            booklet.TrainingLevel.Name,
            booklet.Status.ToCode(),
            booklet.StartedAt,
            booklet.Branch is { } branch ? new BranchDto(branch.Code, branch.Name) : null,
            leaderCurrentBranch,
            BranchUpdatePending: booklet.RejectedBranch is { } rejected
                && rejected.Code == leaderCurrentBranch?.Code,
            advisory is null ? null : AdvisoryDto.From(advisory),
            booklet.CurrentReviewAssignment is { } review
                ? PersonRefDto.From(review.Reviewer)
                : null,
            DeadlineRules(levelCode, booklet.Branch?.Code ?? leaderCurrentBranch?.Code),
            KeyDates(booklet),
            booklet.NextSubmission is { } next
                ? new NextSubmissionDto(next.Number, next.Version, next.IsAvailable)
                : null,
            booklet
                .Submissions.OrderBy(x => x.Number)
                .ThenBy(x => x.Version)
                .Select(x => new BookletSubmissionDto(x.Number, x.Version, x.Status.ToCode()))
                .ToArray(),
            booklet.ClosedBy is { } actor && booklet.ClosedAt is { } at
                ? new BookletClosureDto(
                    booklet.Status.ToCode(),
                    booklet.ClosureReason,
                    PersonRefDto.From(actor),
                    at
                )
                : null
        );
    }

    private BookletKeyDatesDto? KeyDates(Booklet booklet)
    {
        if (booklet.KeyDates is not { } dates)
            return null;
        var today = clock.GetBoliviaToday();
        return new BookletKeyDatesDto(
            dates.StartDate,
            Dto(KeyDateProgress.ForCycleEnd(dates.CycleEnd, today, rules.DueSoonDays)),
            Dto(Submission(dates.SecondSubmission, number: 2)),
            Dto(Submission(dates.ThirdSubmission, number: 3))
        );

        KeyDateProgress Submission(DateOnly date, int number) =>
            KeyDateProgress.ForSubmission(
                date,
                booklet.FirstSubmittedOn(number),
                today,
                rules.DueSoonDays
            );

        static KeyDateDto Dto(KeyDateProgress progress) =>
            new(progress.Date, progress.Status.ToCode(), progress.IsOverdue);
    }

    private DeadlineRulesDto DeadlineRules(string levelCode, string? branchCode) =>
        new(
            branchCode is null ? rules.DeadlineMeeting : rules.DeadlineMeetingFor(branchCode),
            branchCode is null ? rules.RoversDeadlineMeeting : null,
            rules.MeetingsPerCycle,
            rules.CyclesFor(levelCode),
            rules.SecondSubmissionDays,
            rules.ThirdSubmissionYears
        );
}
