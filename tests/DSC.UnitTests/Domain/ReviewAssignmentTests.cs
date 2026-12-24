using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Services;
using DSC.Domain.ValueObjects;

namespace DSC.UnitTests.Domain;

public class ReviewAssignmentTests
{
    private const long Leader = 1;
    private const long Advisor = 2;
    private const long Reviewer = 3;
    private const long Other = 4;
    private static readonly DateTime T0 = new(2027, 3, 7, 2, 0, 0, DateTimeKind.Utc);

    private static Booklet AdvisedBooklet()
    {
        var booklet = Booklet.Start(Leader, new TrainingLevelId(1), T0);
        Advisory.Request(booklet, Advisor, T0).TryAccept(Advisor, EligibleLevels.Of(Advisor), T0);
        return booklet;
    }

    [Fact]
    public void ManualAssignmentRecordsWhoWhenAndWhyEvenWithoutPreviousReviewer()
    {
        var booklet = AdvisedBooklet();
        var day = new DateOnly(2027, 3, 6);
        booklet.ConfirmBranch(1, new KeyDates(day, day, day, day));
        booklet.Submit(
            new SubmissionSlot(1, 1),
            Advisor,
            [
                SubmissionFile.Create(SubmissionFileKind.Booklet, new FileAsset()),
                SubmissionFile.Create(SubmissionFileKind.ProgramCycle, new FileAsset()),
            ],
            T0
        );
        var change = Assert.Single(
            booklet.AssignManually(Reviewer, Other, T0, "  Disponible  ").Changes
        );
        Assert.Equal(ReviewAssignmentStatus.Pending, change.Status);
        Assert.Equal(Other, change.ChangedByPersonId);
        Assert.Equal(T0, change.ChangedAt);
        Assert.Equal("Disponible", change.Reason);
    }

    [Theory]
    [InlineData(Leader)]
    [InlineData(Advisor)]
    public void TheLeaderAndTheAdvisorCannotReview(long personId) =>
        Assert.Throws<InvalidOperationException>(() =>
            AdvisedBooklet().AssignReviewer(personId, T0)
        );

    [Fact]
    public void AFormerAdvisorWhoMadeASubmissionCannotReview()
    {
        var booklet = Booklet.Start(Leader, new TrainingLevelId(1), T0);
        var advisory = Advisory.Request(booklet, Advisor, T0);
        advisory.TryAccept(Advisor, EligibleLevels.Of(Advisor), T0);
        var day = new DateOnly(2027, 3, 6);
        booklet.ConfirmBranch(1, new KeyDates(day, day, day, day));
        booklet.Submit(
            new SubmissionSlot(1, 1),
            Advisor,
            [
                SubmissionFile.Create(SubmissionFileKind.Booklet, new FileAsset()),
                SubmissionFile.Create(SubmissionFileKind.ProgramCycle, new FileAsset()),
            ],
            T0
        );
        advisory.Terminate(Leader, T0);

        Assert.Equal([Advisor], booklet.SubmittedByPersonIds);
        Assert.Throws<InvalidOperationException>(() => booklet.AssignReviewer(Advisor, T0));
        booklet.AssignReviewer(Reviewer, T0);
    }

    [Fact]
    public void ABookletHasASingleCurrentReviewer()
    {
        var booklet = AdvisedBooklet();
        var first = booklet.AssignReviewer(Reviewer, T0);
        Assert.Throws<InvalidOperationException>(() => booklet.AssignReviewer(Other, T0));

        booklet.ReleaseReviewer(Advisor, T0.AddHours(1));
        booklet.AssignReviewer(Other, T0.AddHours(1));

        Assert.False(booklet.IsReviewedBy(Reviewer));
        Assert.True(booklet.IsReviewedBy(Other));
        Assert.Equal(
            [(ReviewAssignmentStatus.Pending, null), (ReviewAssignmentStatus.Replaced, Advisor)],
            first.Changes.Select(x => (x.Status, x.ChangedByPersonId))
        );
    }

    [Fact]
    public void WhoRejectedIsOnlyAssignableByHandButWhoWasReplacedIsAlwaysAssignable()
    {
        var booklet = AdvisedBooklet();
        booklet.AssignReviewer(Reviewer, T0).Reject(Reviewer, T0);
        Assert.False(booklet.CanAssignAutomatically(Reviewer));
        Assert.True(booklet.CanAssignManually(Reviewer));
        Assert.Throws<InvalidOperationException>(() => booklet.AssignReviewer(Reviewer, T0));

        booklet.AssignReviewer(Other, T0);
        booklet.ReleaseReviewer(null, T0);
        booklet.AssignReviewer(Other, T0);

        Assert.True(booklet.IsReviewedBy(Other));
    }

    [Fact]
    public void AClosedBookletNeitherChangesReviewerNorTakesAnswers()
    {
        var booklet = AdvisedBooklet();
        var assignment = booklet.AssignReviewer(Reviewer, T0);
        booklet.MarkNotApproved(10, T0, "Plazo vencido");
        Assert.False(assignment.IsCurrent);

        Assert.Throws<BookletClosedException>(() => assignment.Accept(Reviewer, T0));
        Assert.Throws<BookletClosedException>(() => assignment.Reject(Reviewer, T0));
        Assert.Throws<BookletClosedException>(() => booklet.ReleaseReviewer(null, T0));
        Assert.Throws<BookletClosedException>(() => booklet.AssignReviewer(Other, T0));
    }
}
