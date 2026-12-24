using DSC.Domain.Entities;
using DSC.Domain.Exceptions;

namespace DSC.UnitTests.Domain;

public class ReviewCommissionMembershipTests
{
    private const long InviteePersonId = 42;
    private const long InviteeUserId = 43;
    private const long ManagerUserId = 7;
    private static readonly TimeSpan Validity = TimeSpan.FromDays(7);
    private static readonly DateTime Now = new(2027, 1, 10, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AnInvitationStaysPendingForItsValidity()
    {
        var membership = Invite();

        Assert.Equal(InviteePersonId, membership.PersonId);
        Assert.Equal(ReviewCommissionMembershipStatus.Pending, membership.Status);
        Assert.False(membership.IsMember);
        Assert.Equal(Now, membership.InvitedAt);
        Assert.Equal(Now.AddDays(7), membership.ExpiresAt);
        AssertChange(membership, ReviewCommissionMembershipStatus.Pending, ManagerUserId, Now);
    }

    [Theory]
    [InlineData("ASESOR_PERSONAL_FORMACION")]
    [InlineData("IM III")]
    public void ALeaderMissingALevelCannotBeInvited(string heldLevel)
    {
        Assert.Throws<ReviewCommissionInviteeNotEligibleException>(() =>
            Invite(levels: [Granted(heldLevel)])
        );
    }

    [Fact]
    public void LevelsBelongingToAnotherPersonDoNotMakeTheInviteeEligible()
    {
        Assert.Throws<ReviewCommissionInviteeNotEligibleException>(() =>
            Invite(
                levels:
                [
                    Granted("ASESOR_PERSONAL_FORMACION", personId: InviteePersonId + 1),
                    Granted("IM III", personId: InviteePersonId + 1),
                ]
            )
        );
    }

    [Fact]
    public void AcceptingMakesTheInviteeAMember()
    {
        var membership = Invite();

        membership.TryAccept(
            InviteePersonId,
            InviteeUserId,
            EligibleLevels.Of(InviteePersonId),
            Now.AddDays(1)
        );

        Assert.True(membership.IsMember);
        Assert.Equal(ReviewCommissionMembershipStatus.Accepted, membership.Status);
        AssertChange(
            membership,
            ReviewCommissionMembershipStatus.Accepted,
            InviteeUserId,
            Now.AddDays(1)
        );
        Assert.Equal(2, membership.Changes.Count);
    }

    [Theory]
    [InlineData("ASESOR_PERSONAL_FORMACION")]
    [InlineData("IM III")]
    public void AcceptingWithoutARequiredLevelCancelsTheInvitationAndAdmitsAnother(string heldLevel)
    {
        var membership = Invite();

        Assert.False(
            membership.TryAccept(
                InviteePersonId,
                InviteeUserId,
                [Granted(heldLevel), .. EligibleLevels.Of(InviteePersonId + 1)],
                Now.AddDays(1)
            )
        );

        Assert.False(membership.IsMember);
        AssertChange(
            membership,
            ReviewCommissionMembershipStatus.Cancelled,
            InviteeUserId,
            Now.AddDays(1)
        );
        Assert.NotNull(membership.Changes.Last().Reason);
        Assert.Throws<ReviewCommissionInvitationCancelledException>(() =>
            membership.Reject(InviteePersonId, InviteeUserId, Now.AddDays(1))
        );
        Assert.False(membership.TryExpire(membership.ExpiresAt));
        Assert.Equal(
            ReviewCommissionMembershipStatus.Pending,
            Invite(history: [membership]).Status
        );
    }

    [Fact]
    public void RejectingClosesTheInvitation()
    {
        var membership = Invite();

        membership.Reject(InviteePersonId, InviteeUserId, Now.AddDays(1));

        Assert.False(membership.IsMember);
        AssertChange(
            membership,
            ReviewCommissionMembershipStatus.Rejected,
            InviteeUserId,
            Now.AddDays(1)
        );
    }

    [Fact]
    public void OnlyTheInviteeResponds()
    {
        var membership = Invite();

        Assert.Throws<ResourceAccessDeniedException>(() =>
            membership.TryAccept(99, ManagerUserId, EligibleLevels.Of(99), Now)
        );
        Assert.Throws<ResourceAccessDeniedException>(() =>
            membership.Reject(99, ManagerUserId, Now)
        );
        Assert.Equal(ReviewCommissionMembershipStatus.Pending, membership.Status);
        Assert.Single(membership.Changes);
    }

    [Fact]
    public void AnInvitationIsAnsweredOnce()
    {
        var membership = Accepted();

        Assert.Throws<ReviewCommissionInvitationAlreadyAnsweredException>(() =>
            membership.Reject(InviteePersonId, InviteeUserId, Now)
        );
        Assert.True(membership.IsMember);
    }

    [Fact]
    public void AnOverdueInvitationCannotBeAnsweredEvenBeforeTheDailyProcess()
    {
        var membership = Invite();

        Assert.Throws<ReviewCommissionInvitationExpiredException>(() =>
            membership.TryAccept(
                InviteePersonId,
                InviteeUserId,
                EligibleLevels.Of(InviteePersonId),
                membership.ExpiresAt
            )
        );
        Assert.Throws<ReviewCommissionInvitationExpiredException>(() =>
            membership.Reject(InviteePersonId, InviteeUserId, membership.ExpiresAt)
        );
        membership.TryAccept(
            InviteePersonId,
            InviteeUserId,
            EligibleLevels.Of(InviteePersonId),
            membership.ExpiresAt.AddSeconds(-1)
        );
        Assert.True(membership.IsMember);
    }

    [Fact]
    public void ExpiringIsRecordedWithoutAUser()
    {
        var membership = Invite();

        Assert.False(membership.TryExpire(membership.ExpiresAt.AddSeconds(-1)));
        Assert.True(membership.TryExpire(membership.ExpiresAt));
        Assert.False(membership.TryExpire(membership.ExpiresAt));

        Assert.False(membership.IsMember);
        AssertChange(
            membership,
            ReviewCommissionMembershipStatus.Expired,
            null,
            membership.ExpiresAt
        );
        Assert.Equal(2, membership.Changes.Count);
        Assert.Throws<ReviewCommissionInvitationExpiredException>(() =>
            membership.TryAccept(
                InviteePersonId,
                InviteeUserId,
                EligibleLevels.Of(InviteePersonId),
                membership.ExpiresAt
            )
        );
    }

    [Fact]
    public void AnAnsweredInvitationNeverExpires()
    {
        Assert.False(Accepted().TryExpire(Now.AddYears(1)));
    }

    [Theory]
    [InlineData("  Cambio de distrito  ", "Cambio de distrito")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void RemovingAMemberKeepsWhoWhenAndTheOptionalReason(string? reason, string? stored)
    {
        var membership = Accepted();

        membership.Remove(ManagerUserId, reason, Now.AddDays(30));

        Assert.False(membership.IsMember);
        AssertChange(
            membership,
            ReviewCommissionMembershipStatus.Removed,
            ManagerUserId,
            Now.AddDays(30)
        );
        Assert.Equal(stored, membership.Changes.Last().Reason);
    }

    [Fact]
    public void OnlyMembersCanBeRemoved()
    {
        Assert.Throws<NotAReviewCommissionMemberException>(() =>
            Invite().Remove(ManagerUserId, null, Now)
        );
    }

    [Fact]
    public void TheRemovalReasonHasALimit()
    {
        var membership = Accepted();

        Assert.Throws<RequestValidationException>(() =>
            membership.Remove(ManagerUserId, new string('x', 256), Now)
        );
        Assert.True(membership.IsMember);
    }

    [Fact]
    public void SomeoneInvitedOrMemberCannotBeInvitedAgain()
    {
        Assert.Throws<AlreadyInReviewCommissionException>(() => Invite(history: [Invite()]));
        Assert.Throws<AlreadyInReviewCommissionException>(() => Invite(history: [Accepted()]));
    }

    [Fact]
    public void AfterRejectionRemovalOrExpiryTheLeaderCanBeInvitedAgain()
    {
        var rejected = Invite();
        rejected.Reject(InviteePersonId, InviteeUserId, Now);
        var removed = Accepted();
        removed.Remove(ManagerUserId, null, Now);
        var expired = Invite();
        expired.TryExpire(expired.ExpiresAt);

        Assert.Equal(
            ReviewCommissionMembershipStatus.Pending,
            Invite(history: [rejected, removed, expired]).Status
        );
    }

    [Fact]
    public void InvitingAgainExpiresAnOverdueInvitationFirst()
    {
        var overdue = Invite();

        var renewed = Invite(history: [overdue], now: overdue.ExpiresAt);

        Assert.Equal(ReviewCommissionMembershipStatus.Expired, overdue.Status);
        Assert.Equal(ReviewCommissionMembershipStatus.Pending, renewed.Status);
    }

    private static ReviewCommissionMembership Invite(
        IEnumerable<ScoutLeaderTrainingLevel>? levels = null,
        IEnumerable<ReviewCommissionMembership>? history = null,
        DateTime? now = null
    ) =>
        ReviewCommissionMembership.Invite(
            InviteePersonId,
            levels ?? EligibleLevels.Of(InviteePersonId),
            history ?? [],
            ManagerUserId,
            now ?? Now,
            Validity
        );

    private static ReviewCommissionMembership Accepted()
    {
        var membership = Invite();
        membership.TryAccept(
            InviteePersonId,
            InviteeUserId,
            EligibleLevels.Of(InviteePersonId),
            Now
        );
        return membership;
    }

    private static void AssertChange(
        ReviewCommissionMembership membership,
        string status,
        long? userId,
        DateTime changedAt
    )
    {
        var change = membership.Changes.Last();
        Assert.Equal(membership.Status, change.Status);
        Assert.Equal(
            (status, userId, changedAt),
            (change.Status, change.ChangedByUserId, change.ChangedAt)
        );
    }

    private static ScoutLeaderTrainingLevel Granted(string code, long personId = InviteePersonId) =>
        EligibleLevels.Granted(code, personId);
}
