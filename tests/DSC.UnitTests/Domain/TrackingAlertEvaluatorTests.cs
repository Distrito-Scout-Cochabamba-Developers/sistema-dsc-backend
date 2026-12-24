using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Domain.ValueObjects;

namespace DSC.UnitTests.Domain;

public class TrackingAlertEvaluatorTests
{
    private const long Leader = 10;
    private const long Advisor = 20;
    private const long Reviewer = 30;
    private const int ReviewDays = 14;
    private const int DueSoonDays = 7;

    // 02:00 UTC del 7 de marzo = 22:00 del 6 de marzo en Bolivia.
    private static readonly DateTime FirstSubmittedAtUtc = new(
        2027,
        3,
        7,
        2,
        0,
        0,
        DateTimeKind.Utc
    );
    private static readonly DateOnly FirstSubmittedOn = new(2027, 3, 6);
    private static readonly DateOnly SecondDue = new(2027, 5, 8);
    private static readonly DateOnly ThirdDue = new(2028, 1, 30);

    [Fact]
    public void AlertCodesMatchContract()
    {
        Assert.Equal("REVIEW_OVERDUE", TrackingAlert.ReviewOverdue.ToCode());
        Assert.Equal("KEY_DATE_OVERDUE", TrackingAlert.KeyDateOverdue.ToCode());
        Assert.Equal("NO_REVIEWER", TrackingAlert.NoReviewer.ToCode());
        Assert.Equal("NO_ADVISOR", TrackingAlert.NoAdvisor.ToCode());

        foreach (var alert in Enum.GetValues<TrackingAlert>())
        {
            Assert.True(TrackingAlertCodes.TryParse(alert.ToCode(), out var parsed));
            Assert.Equal(alert, parsed);
        }

        Assert.False(TrackingAlertCodes.TryParse("UNKNOWN", out _));
        Assert.False(TrackingAlertCodes.TryParse("review_overdue", out _));
    }

    [Fact]
    public void BookletWithoutFirstSubmissionOnlyRaisesNoAdvisorUntilAccepted()
    {
        var booklet = Booklet.Start(Leader, new TrainingLevelId(1), FirstSubmittedAtUtc);
        var advisory = Advisory.Request(booklet, Advisor, FirstSubmittedAtUtc);

        Assert.Equal(
            [TrackingAlert.NoAdvisor],
            TrackingAlertEvaluator.Evaluate(booklet, FirstSubmittedOn, ReviewDays, DueSoonDays)
        );

        advisory.TryAccept(Advisor, EligibleLevels.Of(Advisor), FirstSubmittedAtUtc.AddHours(1));

        Assert.Empty(
            TrackingAlertEvaluator.Evaluate(booklet, FirstSubmittedOn, ReviewDays, DueSoonDays)
        );
    }

    [Fact]
    public void ReviewOverdueStartsOnDayFifteenAndClearsOnceReviewed()
    {
        var (booklet, first) = SubmittedBookletWithReviewer(acceptReviewer: true);

        // Día 14 (20/03/2027): todavía en plazo.
        Assert.Empty(
            TrackingAlertEvaluator.Evaluate(
                booklet,
                FirstSubmittedOn.AddDays(14),
                ReviewDays,
                DueSoonDays
            )
        );

        // Día 15 (21/03/2027): revisión vencida.
        Assert.Equal(
            [TrackingAlert.ReviewOverdue],
            TrackingAlertEvaluator.Evaluate(
                booklet,
                FirstSubmittedOn.AddDays(15),
                ReviewDays,
                DueSoonDays
            )
        );

        // Revisado en día 15: deja de alertar.
        var file = first.Files.First();
        booklet.FinishReview(
            first.Id,
            Reviewer,
            SubmissionStatus.Observed,
            [new ObservedFile(file.Id, "Revisar")],
            FirstSubmittedAtUtc.AddDays(15)
        );

        Assert.Empty(
            TrackingAlertEvaluator.Evaluate(
                booklet,
                FirstSubmittedOn.AddDays(16),
                ReviewDays,
                DueSoonDays
            )
        );
    }

    [Fact]
    public void KeyDateOverdueStartsTheDayAfterDueDateAndClearsOnceSubmittedEvenIfLate()
    {
        var (booklet, first) = SubmittedBookletWithReviewer(acceptReviewer: true);
        var file = first.Files.First();
        booklet.FinishReview(
            first.Id,
            Reviewer,
            SubmissionStatus.Observed,
            [new ObservedFile(file.Id, "Revisar")],
            FirstSubmittedAtUtc.AddDays(2)
        );

        // El día límite del segundo envío aún está por vencer, no vencido.
        Assert.Empty(TrackingAlertEvaluator.Evaluate(booklet, SecondDue, ReviewDays, DueSoonDays));

        // Al día siguiente vence la fecha clave del segundo envío.
        Assert.Equal(
            [TrackingAlert.KeyDateOverdue],
            TrackingAlertEvaluator.Evaluate(booklet, SecondDue.AddDays(1), ReviewDays, DueSoonDays)
        );

        // Si el segundo envío se realiza tarde, su estado pasa a MET y no genera alerta.
        var lateSecondUtc = SecondDue.AddDays(2).ToBoliviaDayStartUtc().AddHours(10);
        booklet.Submit(new SubmissionSlot(2, 1), Advisor, Files(), lateSecondUtc);

        Assert.Empty(
            TrackingAlertEvaluator.Evaluate(booklet, SecondDue.AddDays(3), ReviewDays, DueSoonDays)
        );
    }

    [Fact]
    public void ThirdSubmissionOverdueTriggersKeyDateOverdueUnlessAlreadySubmitted()
    {
        var pending = new TrackingAlertInput(
            BookletStatus.InProgress,
            CurrentSubmission: null,
            HasFirstSubmission: true,
            HasCurrentReviewer: true,
            HasAcceptedAdvisor: true,
            SecondSubmissionDueDate: SecondDue,
            SecondSubmissionFirstOn: SecondDue.AddDays(-1),
            ThirdSubmissionDueDate: ThirdDue,
            ThirdSubmissionFirstOn: null
        );

        Assert.Empty(TrackingAlertEvaluator.Evaluate(pending, ThirdDue, ReviewDays, DueSoonDays));
        Assert.Equal(
            [TrackingAlert.KeyDateOverdue],
            TrackingAlertEvaluator.Evaluate(pending, ThirdDue.AddDays(1), ReviewDays, DueSoonDays)
        );

        var submittedLate = pending with { ThirdSubmissionFirstOn = ThirdDue.AddDays(5) };
        Assert.Empty(
            TrackingAlertEvaluator.Evaluate(
                submittedLate,
                ThirdDue.AddDays(10),
                ReviewDays,
                DueSoonDays
            )
        );

        // Si ambos vencen a la vez, KEY_DATE_OVERDUE aparece una sola vez.
        var bothOverdue = pending with
        {
            SecondSubmissionFirstOn = null,
        };
        Assert.Equal(
            [TrackingAlert.KeyDateOverdue],
            TrackingAlertEvaluator.Evaluate(
                bothOverdue,
                ThirdDue.AddDays(1),
                ReviewDays,
                DueSoonDays
            )
        );
    }

    [Fact]
    public void NoReviewerAppliesAfterFirstSubmissionUnlessPendingAssignedOrThirdApproved()
    {
        var (booklet, _) = SubmittedBookletWithReviewer(acceptReviewer: false);

        // Revisor PENDING cuenta como vigente: sin alerta NO_REVIEWER.
        Assert.Empty(
            TrackingAlertEvaluator.Evaluate(booklet, FirstSubmittedOn, ReviewDays, DueSoonDays)
        );

        // Sin revisor vigente tras el primer envío: NO_REVIEWER.
        booklet.ReleaseReviewer(null, FirstSubmittedAtUtc.AddHours(1));
        Assert.Equal(
            [TrackingAlert.NoReviewer],
            TrackingAlertEvaluator.Evaluate(booklet, FirstSubmittedOn, ReviewDays, DueSoonDays)
        );

        // En THIRD_SUBMISSION_APPROVED no aplica NO_REVIEWER.
        booklet.MarkThirdSubmissionApproved();
        Assert.Empty(
            TrackingAlertEvaluator.Evaluate(booklet, FirstSubmittedOn, ReviewDays, DueSoonDays)
        );
    }

    [Fact]
    public void ThirdSubmissionApprovedWithoutAcceptedAdvisorStillRaisesNoAdvisor()
    {
        var (booklet, _) = SubmittedBookletWithReviewer(acceptReviewer: true);
        booklet.MarkThirdSubmissionApproved();
        booklet.Advisories.Single().Terminate(Leader, FirstSubmittedAtUtc.AddHours(2));

        Assert.Equal(BookletStatus.ThirdSubmissionApproved, booklet.Status);
        Assert.Equal(
            [TrackingAlert.NoAdvisor],
            TrackingAlertEvaluator.Evaluate(booklet, FirstSubmittedOn, ReviewDays, DueSoonDays)
        );
    }

    [Theory]
    [InlineData(BookletStatus.LevelConfirmed)]
    [InlineData(BookletStatus.NotApproved)]
    public void ClosedBookletsNeverEmitAlerts(BookletStatus closedStatus)
    {
        var (_, first) = SubmittedBookletWithReviewer(acceptReviewer: false);
        var input = new TrackingAlertInput(
            closedStatus,
            CurrentSubmission: first,
            HasFirstSubmission: true,
            HasCurrentReviewer: false,
            HasAcceptedAdvisor: false,
            SecondSubmissionDueDate: SecondDue,
            SecondSubmissionFirstOn: null,
            ThirdSubmissionDueDate: ThirdDue,
            ThirdSubmissionFirstOn: null
        );

        Assert.Empty(
            TrackingAlertEvaluator.Evaluate(input, ThirdDue.AddDays(30), ReviewDays, DueSoonDays)
        );
    }

    [Fact]
    public void ActiveBookletCanCombineAllFourAlerts()
    {
        var (booklet, _) = SubmittedBookletWithReviewer(acceptReviewer: false);
        booklet.ReleaseReviewer(null, FirstSubmittedAtUtc.AddHours(1));
        booklet.Advisories.Single().Terminate(Leader, FirstSubmittedAtUtc.AddHours(2));

        var alerts = TrackingAlertEvaluator.Evaluate(
            booklet,
            SecondDue.AddDays(1),
            ReviewDays,
            DueSoonDays
        );

        Assert.Equal(
            [
                TrackingAlert.ReviewOverdue,
                TrackingAlert.KeyDateOverdue,
                TrackingAlert.NoReviewer,
                TrackingAlert.NoAdvisor,
            ],
            alerts
        );
    }

    private static (Booklet Booklet, Submission First) SubmittedBookletWithReviewer(
        bool acceptReviewer
    )
    {
        var booklet = Booklet.Start(Leader, new TrainingLevelId(1), FirstSubmittedAtUtc);
        Advisory
            .Request(booklet, Advisor, FirstSubmittedAtUtc)
            .TryAccept(Advisor, EligibleLevels.Of(Advisor), FirstSubmittedAtUtc);
        booklet.ConfirmBranch(
            1,
            new KeyDates(new DateOnly(2027, 1, 30), new DateOnly(2027, 4, 17), SecondDue, ThirdDue)
        );
        var first = booklet.Submit(new SubmissionSlot(1, 1), Advisor, Files(), FirstSubmittedAtUtc);
        var assignment = booklet.AssignReviewer(Reviewer, FirstSubmittedAtUtc);
        if (acceptReviewer)
            assignment.Accept(Reviewer, FirstSubmittedAtUtc);
        return (booklet, first);
    }

    private static SubmissionFile[] Files() =>
        [
            SubmissionFile.Create(SubmissionFileKind.Booklet, new FileAsset()),
            SubmissionFile.Create(SubmissionFileKind.ProgramCycle, new FileAsset()),
        ];
}
