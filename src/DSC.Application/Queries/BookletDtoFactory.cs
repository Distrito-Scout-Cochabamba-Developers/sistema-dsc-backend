using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;

namespace DSC.Application.Queries;

/// <summary>Arma el cuadernillo que ve el usuario, sin autorización: quien la reutilice valida el acceso.</summary>
public class BookletDtoFactory(ILeaderBranchQuery branches, KeyDateRules rules)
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
            Branch: null,
            leaderCurrentBranch,
            BranchUpdatePending: booklet.RejectedBranch is { } rejected
                && rejected.Code == leaderCurrentBranch?.Code,
            advisory is null ? null : AdvisoryDto.From(advisory),
            Reviewer: null,
            DeadlineRules(levelCode, leaderCurrentBranch?.Code),
            KeyDates: null,
            NextSubmission: null,
            Submissions: []
        );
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
