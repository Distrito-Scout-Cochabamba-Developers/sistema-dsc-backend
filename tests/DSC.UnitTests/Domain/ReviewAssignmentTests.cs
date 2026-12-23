using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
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
        Advisory.Request(booklet, Advisor, T0).Accept(Advisor, T0);
        return booklet;
    }

    [Theory]
    [InlineData(Leader)]
    [InlineData(Advisor)]
    public void TheLeaderAndTheAdvisorCannotReview(long personId) =>
        Assert.Throws<InvalidOperationException>(() =>
            AdvisedBooklet().AssignReviewer(personId, T0)
        );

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
    public void WhoRejectedCannotBeAssignedAgainButWhoWasReplacedCan()
    {
        var booklet = AdvisedBooklet();
        booklet.AssignReviewer(Reviewer, T0).Reject(Reviewer, T0);
        Assert.Equal([Reviewer], booklet.RejectedByPersonIds);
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
        booklet.MarkNotApproved();

        Assert.Throws<BookletClosedException>(() => assignment.Accept(Reviewer, T0));
        Assert.Throws<BookletClosedException>(() => assignment.Reject(Reviewer, T0));
        Assert.Throws<BookletClosedException>(() => booklet.ReleaseReviewer(null, T0));
        Assert.Throws<BookletClosedException>(() => booklet.AssignReviewer(Other, T0));
    }
}
