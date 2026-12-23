using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Services;

namespace DSC.UnitTests.Domain;

public class BookletStartPolicyTests
{
    [Fact]
    public void ActiveImIIIAllowsRetryOnlyAfterLatestImI_IIWasNotApproved()
    {
        BookletProgressSnapshot third = new("IM III", BookletStatus.InProgress, false);
        BookletProgressSnapshot failed = new("IM I-II", BookletStatus.NotApproved, true);
        BookletProgressSnapshot completed = new("IM I-II", BookletStatus.LevelConfirmed, true);
        Assert.Equal(
            "IM I-II",
            BookletStartPolicy.Evaluate([], [third, failed, completed]).LevelCode
        );
        Assert.False(BookletStartPolicy.Evaluate([], [third, completed, failed]).CanStart);
        Assert.False(BookletStartPolicy.Evaluate([Granted("IM I-II")], [third, failed]).CanStart);
        Assert.False(
            BookletStartPolicy
                .Evaluate([], [third, failed with { Status = BookletStatus.InProgress }, failed])
                .CanStart
        );
    }

    private static readonly DateTime Now = new(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void LeaderWithoutYouthProgramLevelsStartsImI_II()
    {
        var result = BookletStartPolicy.Evaluate([], []);

        Assert.True(result.CanStart);
        Assert.Equal("IM I-II", result.LevelCode);
        Assert.Null(result.BlockedReason);
        Assert.Equal("IM I-II", result.EnsureAllowed());
    }

    [Fact]
    public void NonYouthProgramLevelsDoNotAffectAutomaticLevel()
    {
        var levels = new[]
        {
            Granted("NIVEL_GRUPO"),
            Granted("NIVEL_DISTRITO"),
            Granted("ASESOR_PERSONAL_FORMACION"),
        };

        var result = BookletStartPolicy.Evaluate(levels, []);

        Assert.True(result.CanStart);
        Assert.Equal("IM I-II", result.LevelCode);
        Assert.Null(result.BlockedReason);
    }

    [Fact]
    public void LeaderWithImI_IIStartsImIII()
    {
        var levels = new[] { Granted("IM I-II") };

        var result = BookletStartPolicy.Evaluate(levels, []);

        Assert.True(result.CanStart);
        Assert.Equal("IM III", result.LevelCode);
        Assert.Null(result.BlockedReason);
    }

    [Fact]
    public void LeaderWithImIIICannotStart()
    {
        var levels = new[] { Granted("IM I-II"), Granted("IM III") };

        var result = BookletStartPolicy.Evaluate(levels, []);

        Assert.False(result.CanStart);
        Assert.Null(result.LevelCode);
        Assert.Equal(BookletStartBlockedReason.LevelCompleted, result.BlockedReason);
        Assert.Throws<BookletLevelCompletedException>(() => result.EnsureAllowed());
    }

    [Fact]
    public void LeaderWithOnlyImIIIAlsoCannotStart()
    {
        var levels = new[] { Granted("IM III") };

        var result = BookletStartPolicy.Evaluate(levels, []);

        Assert.False(result.CanStart);
        Assert.Equal(BookletStartBlockedReason.LevelCompleted, result.BlockedReason);
    }

    [Theory]
    [InlineData(BookletStatus.AwaitingAdvisor)]
    [InlineData(BookletStatus.InProgress)]
    public void ActiveImI_IIBookletWithoutThirdSubmissionBlocksNewBooklet(BookletStatus status)
    {
        // Ajuste R0 #2: sin envío número 3 (aunque el 2do esté aprobado y habilite el 3ro), sigue bloqueado.
        var booklets = new[]
        {
            new BookletProgressSnapshot("IM I-II", status, HasThirdSubmission: false),
        };

        var result = BookletStartPolicy.Evaluate([], booklets);

        Assert.False(result.CanStart);
        Assert.Null(result.LevelCode);
        Assert.Equal(BookletStartBlockedReason.ThirdSubmissionRequired, result.BlockedReason);
        Assert.Throws<BookletThirdSubmissionRequiredException>(() => result.EnsureAllowed());
    }

    [Theory]
    [InlineData(BookletStatus.InProgress, true)]
    [InlineData(BookletStatus.AwaitingAdvisor, true)]
    [InlineData(BookletStatus.ThirdSubmissionApproved, true)]
    [InlineData(BookletStatus.ThirdSubmissionApproved, false)]
    public void ActiveImI_IIBookletWithThirdSubmissionAllowsStartingImIII(
        BookletStatus status,
        bool hasThirdSubmission
    )
    {
        var booklets = new[]
        {
            new BookletProgressSnapshot("IM I-II", status, HasThirdSubmission: hasThirdSubmission),
        };

        var result = BookletStartPolicy.Evaluate([], booklets);

        Assert.True(result.CanStart);
        Assert.Equal("IM III", result.LevelCode);
        Assert.Null(result.BlockedReason);
    }

    [Theory]
    [InlineData(BookletStatus.AwaitingAdvisor)]
    [InlineData(BookletStatus.InProgress)]
    [InlineData(BookletStatus.ThirdSubmissionApproved)]
    public void ActiveImIIIBookletBlocksStartingAnother(BookletStatus imIIIStatus)
    {
        var booklets = new[]
        {
            new BookletProgressSnapshot(
                "IM I-II",
                BookletStatus.InProgress,
                HasThirdSubmission: true
            ),
            new BookletProgressSnapshot("IM III", imIIIStatus, HasThirdSubmission: false),
        };

        var result = BookletStartPolicy.Evaluate([], booklets);

        Assert.False(result.CanStart);
        Assert.Null(result.LevelCode);
        Assert.Equal(BookletStartBlockedReason.BookletActive, result.BlockedReason);
        Assert.Throws<BookletAlreadyActiveException>(() => result.EnsureAllowed());
    }

    [Fact]
    public void LeaderWithImI_IIAndActiveImIIIBookletIsBlockedAsBookletActive()
    {
        var levels = new[] { Granted("IM I-II") };
        var booklets = new[]
        {
            new BookletProgressSnapshot(
                "IM III",
                BookletStatus.InProgress,
                HasThirdSubmission: false
            ),
        };

        var result = BookletStartPolicy.Evaluate(levels, booklets);

        Assert.False(result.CanStart);
        Assert.Equal(BookletStartBlockedReason.BookletActive, result.BlockedReason);
    }

    [Fact]
    public void WithdrawnLevelsAreIgnored()
    {
        var withdrawnImIII = Granted("IM III");
        withdrawnImIII.Withdraw("Error de carga", 2, Now);
        var levels = new[] { Granted("IM I-II"), withdrawnImIII };

        var result = BookletStartPolicy.Evaluate(levels, []);

        Assert.True(result.CanStart);
        Assert.Equal("IM III", result.LevelCode);

        var withdrawnImI_II = Granted("IM I-II");
        withdrawnImI_II.Withdraw("Error de carga", 2, Now);

        var fromScratch = BookletStartPolicy.Evaluate([withdrawnImI_II], []);
        Assert.True(fromScratch.CanStart);
        Assert.Equal("IM I-II", fromScratch.LevelCode);
    }

    [Fact]
    public void NotApprovedBookletAllowsStartingSameLevelAgain()
    {
        var notApprovedImI_II = new[]
        {
            new BookletProgressSnapshot(
                "IM I-II",
                BookletStatus.NotApproved,
                HasThirdSubmission: false
            ),
        };
        var retryImI_II = BookletStartPolicy.Evaluate([], notApprovedImI_II);
        Assert.True(retryImI_II.CanStart);
        Assert.Equal("IM I-II", retryImI_II.LevelCode);

        var notApprovedImIII = new[]
        {
            new BookletProgressSnapshot(
                "IM I-II",
                BookletStatus.InProgress,
                HasThirdSubmission: true
            ),
            new BookletProgressSnapshot(
                "IM III",
                BookletStatus.NotApproved,
                HasThirdSubmission: false
            ),
        };
        var retryImIII = BookletStartPolicy.Evaluate([], notApprovedImIII);
        Assert.True(retryImIII.CanStart);
        Assert.Equal("IM III", retryImIII.LevelCode);
    }

    [Fact]
    public void LevelConfirmedImI_IIBookletDoesNotBlockImIII()
    {
        var levels = new[] { Granted("IM I-II") };
        var booklets = new[]
        {
            new BookletProgressSnapshot(
                "IM I-II",
                BookletStatus.LevelConfirmed,
                HasThirdSubmission: true
            ),
        };

        var result = BookletStartPolicy.Evaluate(levels, booklets);

        Assert.True(result.CanStart);
        Assert.Equal("IM III", result.LevelCode);
    }

    [Fact]
    public void BlockedReasonCodesMatchContract()
    {
        Assert.Equal("LEVEL_COMPLETED", BookletStartBlockedReason.LevelCompleted.ToCode());
        Assert.Equal(
            "THIRD_SUBMISSION_REQUIRED",
            BookletStartBlockedReason.ThirdSubmissionRequired.ToCode()
        );
        Assert.Equal("BOOKLET_ACTIVE", BookletStartBlockedReason.BookletActive.ToCode());
    }

    private static ScoutLeaderTrainingLevel Granted(string code)
    {
        var level = ScoutLeaderTrainingLevel.Grant(
            1,
            1,
            TrainingLevelOrigin.ManualRegistration,
            new DateOnly(2025, 8, 10),
            2,
            Now,
            null,
            null,
            new DateOnly(2026, 12, 10),
            []
        );
        level.TrainingLevel = new TrainingLevel(1, code, code, 1);
        return level;
    }
}
