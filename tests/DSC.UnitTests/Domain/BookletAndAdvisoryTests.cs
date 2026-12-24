using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.UnitTests.Domain;

public class BookletAndAdvisoryTests
{
    private const long LeaderId = 10;
    private const long AdvisorA = 20;
    private const long AdvisorB = 30;
    private const long StrangerId = 99;
    private static readonly DateTime T0 = new(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void StartedBookletBeginsAwaitingAdvisorAndActive()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);

        Assert.Equal(LeaderId, booklet.LeaderPersonId);
        Assert.Equal((short)1, booklet.TrainingLevelId.Value);
        Assert.Equal(BookletStatus.AwaitingAdvisor, booklet.Status);
        Assert.Equal(T0, booklet.StartedAt);
        Assert.True(booklet.IsActive);
        Assert.False(booklet.IsClosed);
    }

    [Fact]
    public void RequestingAdvisoryRecordsInitialChangeAndRequiresDifferentAdvisor()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);

        Assert.Throws<SelfAdvisoryNotAllowedException>(() =>
            Advisory.Request(booklet, LeaderId, T0)
        );

        var advisory = Advisory.Request(booklet, AdvisorA, T0);

        Assert.Equal(AdvisoryStatus.Requested, advisory.Status);
        Assert.Equal(AdvisorA, advisory.AdvisorPersonId);
        Assert.Equal(T0, advisory.RequestedAt);
        var change = Assert.Single(advisory.Changes);
        Assert.Equal(AdvisoryStatus.Requested, change.Status);
        Assert.Equal(LeaderId, change.ChangedByPersonId);
        Assert.Equal(T0, change.ChangedAt);
        Assert.Null(change.Reason);
    }

    [Fact]
    public void CannotRequestSecondAdvisoryWhileOneIsOpen()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        Advisory.Request(booklet, AdvisorA, T0);

        Assert.Throws<OpenAdvisoryAlreadyExistsException>(() =>
            Advisory.Request(booklet, AdvisorB, T0.AddMinutes(5))
        );
    }

    [Fact]
    public void AcceptingAdvisoryMovesBookletToInProgressAndRecordsChange()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        var acceptedAt = T0.AddHours(2);

        advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), acceptedAt);

        Assert.Equal(AdvisoryStatus.Accepted, advisory.Status);
        Assert.Equal(BookletStatus.InProgress, booklet.Status);
        Assert.Equal(2, advisory.Changes.Count);
        var last = advisory.Changes.Last();
        Assert.Equal(AdvisoryStatus.Accepted, last.Status);
        Assert.Equal(AdvisorA, last.ChangedByPersonId);
        Assert.Equal(acceptedAt, last.ChangedAt);
        Assert.Null(last.Reason);
    }

    [Theory]
    [InlineData(LeaderId)]
    [InlineData(StrangerId)]
    public void OnlyRequestedAdvisorCanAcceptOrReject(long actorPersonId)
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);

        Assert.Throws<ResourceAccessDeniedException>(() =>
            advisory.TryAccept(actorPersonId, EligibleLevels.Of(actorPersonId), T0.AddHours(1))
        );
        Assert.Throws<ResourceAccessDeniedException>(() =>
            advisory.Reject(actorPersonId, T0.AddHours(1))
        );
        Assert.Equal(AdvisoryStatus.Requested, advisory.Status);
    }

    [Fact]
    public void AlreadyRespondedAdvisoryCannotBeAcceptedOrRejectedAgain()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), T0.AddHours(1));

        Assert.Throws<AdvisoryAlreadyRespondedException>(() =>
            advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), T0.AddHours(2))
        );
        Assert.Throws<AdvisoryAlreadyRespondedException>(() =>
            advisory.Reject(AdvisorA, T0.AddHours(2))
        );
    }

    [Fact]
    public void AcceptingWithoutTheRequiredLevelsCancelsTheRequestAndAllowsANewOne()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);

        Assert.False(advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorB), T0.AddHours(1)));

        Assert.Equal(AdvisoryStatus.Cancelled, advisory.Status);
        Assert.Equal(BookletStatus.AwaitingAdvisor, booklet.Status);
        var change = advisory.Changes.Last();
        Assert.Equal(
            (AdvisoryStatus.Cancelled, AdvisorA),
            (change.Status, change.ChangedByPersonId)
        );
        Assert.NotNull(change.Reason);
        Assert.Throws<AdvisoryCancelledException>(() => advisory.Reject(AdvisorA, T0.AddHours(2)));
        Assert.Equal(
            AdvisoryStatus.Requested,
            Advisory.Request(booklet, AdvisorB, T0.AddHours(2)).Status
        );
    }

    [Fact]
    public void ARequestOfAClosedBookletIsNotCancelled()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        booklet.MarkNotApproved(10, T0, "Plazo vencido");

        Assert.Throws<BookletClosedException>(() => advisory.TryAccept(AdvisorA, [], T0));
        Assert.Equal(AdvisoryStatus.Requested, advisory.Status);
    }

    [Fact]
    public void RejectingAdvisoryKeepsBookletAwaitingAdvisorAndAllowsNewRequest()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var first = Advisory.Request(booklet, AdvisorA, T0);
        var rejectedAt = T0.AddHours(1);

        first.Reject(AdvisorA, rejectedAt);

        Assert.Equal(AdvisoryStatus.Rejected, first.Status);
        Assert.Equal(BookletStatus.AwaitingAdvisor, booklet.Status);
        Assert.Equal(AdvisoryStatus.Rejected, first.Changes.Last().Status);
        Assert.Equal(AdvisorA, first.Changes.Last().ChangedByPersonId);

        var second = Advisory.Request(booklet, AdvisorB, T0.AddHours(2));
        Assert.Equal(AdvisoryStatus.Requested, second.Status);
        Assert.Equal(2, booklet.Advisories.Count);
    }

    [Theory]
    [InlineData(LeaderId, "Cambio de disponibilidad")]
    [InlineData(AdvisorA, null)]
    [InlineData(AdvisorA, "   ")]
    public void LeaderOrAdvisorCanTerminateActiveAdvisoryAndBookletReturnsToAwaitingAdvisor(
        long actorPersonId,
        string? reason
    )
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), T0.AddHours(1));
        var terminatedAt = T0.AddDays(5);

        advisory.Terminate(actorPersonId, terminatedAt, reason);

        Assert.Equal(AdvisoryStatus.Terminated, advisory.Status);
        Assert.Equal(BookletStatus.AwaitingAdvisor, booklet.Status);
        var last = advisory.Changes.Last();
        Assert.Equal(AdvisoryStatus.Terminated, last.Status);
        Assert.Equal(actorPersonId, last.ChangedByPersonId);
        Assert.Equal(terminatedAt, last.ChangedAt);
        Assert.Equal(string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(), last.Reason);

        // Permite solicitar un nuevo asesor tras terminar
        var replacement = Advisory.Request(booklet, AdvisorB, terminatedAt.AddHours(1));
        Assert.Equal(AdvisoryStatus.Requested, replacement.Status);
    }

    [Theory]
    [InlineData(LeaderId)]
    [InlineData(AdvisorA)]
    public void ThirdSubmissionApprovedSurvivesTerminationAndAdmitsAnotherAdvisor(
        long actorPersonId
    )
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), T0.AddHours(1));
        booklet.MarkThirdSubmissionApproved();

        advisory.Terminate(actorPersonId, T0.AddDays(1));
        Assert.Equal(BookletStatus.ThirdSubmissionApproved, booklet.Status);

        var rejected = Advisory.Request(booklet, AdvisorB, T0.AddDays(2));
        rejected.Reject(AdvisorB, T0.AddDays(3));
        Assert.Equal(BookletStatus.ThirdSubmissionApproved, booklet.Status);

        var replacement = Advisory.Request(booklet, AdvisorB, T0.AddDays(4));
        replacement.TryAccept(AdvisorB, EligibleLevels.Of(AdvisorB), T0.AddDays(5));
        Assert.Equal(BookletStatus.ThirdSubmissionApproved, booklet.Status);
        Assert.Equal(AdvisoryStatus.Accepted, replacement.Status);
    }

    [Fact]
    public void StrangerCannotTerminateAdvisory()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), T0.AddHours(1));

        Assert.Throws<ResourceAccessDeniedException>(() =>
            advisory.Terminate(StrangerId, T0.AddDays(1), "Intruso")
        );
    }

    [Fact]
    public void CannotTerminateAdvisoryThatIsNotAccepted()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);

        Assert.Throws<AdvisoryNotActiveException>(() =>
            advisory.Terminate(LeaderId, T0.AddHours(1))
        );

        advisory.Reject(AdvisorA, T0.AddHours(2));
        Assert.Throws<AdvisoryNotActiveException>(() =>
            advisory.Terminate(AdvisorA, T0.AddHours(3))
        );
    }

    [Fact]
    public void TerminationReasonOverMaxLengthIsRejected()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), T0.AddHours(1));
        var tooLong = new string('a', AdvisoryChange.ReasonMaxLength + 1);

        Assert.Throws<InvalidAdvisoryReasonException>(() =>
            advisory.Terminate(LeaderId, T0.AddDays(1), tooLong)
        );
    }

    [Fact]
    public void ClosedBookletLifecycleAndGuards()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), T0.AddHours(1));

        booklet.MarkThirdSubmissionApproved();
        Assert.Equal(BookletStatus.ThirdSubmissionApproved, booklet.Status);
        Assert.True(booklet.IsActive);

        booklet.ConfirmLevel(10, T0.AddDays(1));
        Assert.Equal(10, booklet.ClosedByPersonId);
        Assert.Null(booklet.ClosureReason);
        Assert.Equal(BookletStatus.LevelConfirmed, booklet.Status);
        Assert.True(booklet.IsClosed);

        Assert.Throws<BookletClosedException>(() => booklet.MarkNotApproved(10, T0, "Cierre"));
        Assert.Throws<BookletClosedException>(() =>
            Advisory.Request(booklet, AdvisorB, T0.AddDays(1))
        );
    }

    [Fact]
    public void ActiveBookletCanBeMarkedNotApprovedAndBecomesClosed()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);

        booklet.MarkNotApproved(10, T0, "Plazo vencido");

        Assert.Equal(BookletStatus.NotApproved, booklet.Status);
        Assert.True(booklet.IsClosed);
        Assert.False(booklet.IsActive);
    }

    [Fact]
    public void ReportingIncorrectBranchMarksUpdatePendingUntilBranchChanges()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        Assert.False(booklet.IsBranchUpdatePending(branchId: 2));

        var rejectedAt = T0.AddDays(3);
        booklet.ReportIncorrectBranch(branchId: 2, rejectedAt);

        Assert.Equal((short)2, booklet.RejectedBranchId);
        Assert.Equal(rejectedAt, booklet.BranchRejectedAt);
        Assert.True(booklet.IsBranchUpdatePending(branchId: 2));
        Assert.False(booklet.IsBranchUpdatePending(branchId: 3));
        Assert.False(booklet.IsBranchUpdatePending(branchId: null));

        booklet.ClearRejectedBranch();
        Assert.Null(booklet.RejectedBranchId);
        Assert.Null(booklet.BranchRejectedAt);
        Assert.False(booklet.IsBranchUpdatePending(branchId: 2));
    }

    [Fact]
    public void ClosedBookletCannotReportIncorrectBranch()
    {
        var booklet = Booklet.Start(LeaderId, 1, T0);
        booklet.MarkNotApproved(10, T0, "Plazo vencido");

        Assert.Throws<BookletClosedException>(() =>
            booklet.ReportIncorrectBranch(branchId: 2, T0.AddDays(1))
        );
    }

    [Fact]
    public void StatusCodeMappingsMatchContract()
    {
        Assert.Equal("AWAITING_ADVISOR", BookletStatus.AwaitingAdvisor.ToCode());
        Assert.Equal("IN_PROGRESS", BookletStatus.InProgress.ToCode());
        Assert.Equal("THIRD_SUBMISSION_APPROVED", BookletStatus.ThirdSubmissionApproved.ToCode());
        Assert.Equal("LEVEL_CONFIRMED", BookletStatus.LevelConfirmed.ToCode());
        Assert.Equal("NOT_APPROVED", BookletStatus.NotApproved.ToCode());

        foreach (var status in Enum.GetValues<BookletStatus>())
            Assert.Equal(status, BookletStatusCodes.ToBookletStatus(status.ToCode()));

        Assert.Equal("REQUESTED", AdvisoryStatus.Requested.ToCode());
        Assert.Equal("ACCEPTED", AdvisoryStatus.Accepted.ToCode());
        Assert.Equal("REJECTED", AdvisoryStatus.Rejected.ToCode());
        Assert.Equal("TERMINATED", AdvisoryStatus.Terminated.ToCode());
        Assert.Equal("CANCELLED", AdvisoryStatus.Cancelled.ToCode());

        foreach (var status in Enum.GetValues<AdvisoryStatus>())
            Assert.Equal(status, AdvisoryStatusCodes.ToAdvisoryStatus(status.ToCode()));
    }
}
