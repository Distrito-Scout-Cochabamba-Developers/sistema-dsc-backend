using System.Net;
using System.Net.Http.Json;
using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 4")]
public sealed class ReviewCommissionResponsesHttpTests(RequirementsPostgres postgres)
    : ReviewCommissionHttpHost(postgres)
{
    [Fact]
    public async Task MyInvitationsListsOnlyMyPendingNonExpiredInvitations()
    {
        AuthenticateManager();
        var anaInvite = await InviteOkAsync(AnaEligible);
        await InviteOkAsync(LuisEligible);

        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var mine = await GetMyInvitationsAsync();
        Assert.Equal([anaInvite.Id], mine.Select(m => m.Id));

        Clock.Now = InitialNow.AddDays(7);
        var expired = await GetMyInvitationsAsync();
        Assert.Empty(expired);
    }

    [Fact]
    public async Task AcceptMakesInviteeAMemberAndBlocksDuplicateInvitations()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);

        Clock.Now = InitialNow.AddDays(1);
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var accepted = await RespondOkAsync(invited.Id, "accept");

        Assert.Equal(invited.Id, accepted.Id);
        Assert.Equal(ReviewCommissionMembershipStatus.Accepted, accepted.Status);
        Assert.Equal(
            [
                (ReviewCommissionMembershipStatus.Pending, MartaManagerPerson),
                (ReviewCommissionMembershipStatus.Accepted, AnaEligible),
            ],
            accepted.Changes.Select(c => (c.Status, c.ChangedBy!.PersonId))
        );
        Assert.Empty(await GetMyInvitationsAsync());

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var members = await scope
                .ServiceProvider.GetRequiredService<IReviewCommissionRepository>()
                .ListMemberPersonIdsAsync(CancellationToken.None);
            Assert.Equal([AnaEligible], members);
        }

        AuthenticateManager();
        using var duplicate = await client.PostAsJsonAsync(
            InvitationsPath,
            new { personId = AnaEligible }
        );
        await AssertProblemAsync(
            duplicate,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:already-in-commission"
        );
    }

    [Fact]
    public async Task RejectClosesInvitationAndAllowsReinviting()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);

        Clock.Now = InitialNow.AddDays(2);
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var rejected = await RespondOkAsync(invited.Id, "reject");

        Assert.Equal(ReviewCommissionMembershipStatus.Rejected, rejected.Status);
        Assert.Equal(
            [
                (ReviewCommissionMembershipStatus.Pending, MartaManagerPerson),
                (ReviewCommissionMembershipStatus.Rejected, AnaEligible),
            ],
            rejected.Changes.Select(c => (c.Status, c.ChangedBy!.PersonId))
        );
        Assert.Empty(await GetMyInvitationsAsync());

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var members = await scope
                .ServiceProvider.GetRequiredService<IReviewCommissionRepository>()
                .ListMemberPersonIdsAsync(CancellationToken.None);
            Assert.Empty(members);
        }

        AuthenticateManager();
        using var candidatesResponse = await client.GetAsync(CandidatesPath);
        var candidates = Deserialize<CandidateItem[]>(
            await candidatesResponse.Content.ReadAsStringAsync()
        );
        Assert.Contains(candidates, c => c.PersonId == AnaEligible);

        var reinvited = await InviteOkAsync(AnaEligible);
        Assert.NotEqual(invited.Id, reinvited.Id);
        Assert.Equal(ReviewCommissionMembershipStatus.Pending, reinvited.Status);
    }

    [Fact]
    public async Task OnlyTheInviteeCanAcceptOrReject()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);

        using var managerAccept = await PostActionAsync(invited.Id, "accept");
        await AssertProblemAsync(
            managerAccept,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );

        Authenticate(LuisUser, LuisEligible, "SCOUT_LEADER");
        using var otherAccept = await PostActionAsync(invited.Id, "accept");
        using var otherReject = await PostActionAsync(invited.Id, "reject");
        await AssertProblemAsync(
            otherAccept,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
        await AssertProblemAsync(
            otherReject,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );

        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        Assert.Single(await GetMyInvitationsAsync());
    }

    [Theory]
    [InlineData("accept")]
    [InlineData("reject")]
    public async Task MissingInvitationReturns404(string action)
    {
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");

        using var response = await PostActionAsync(999999, action);

        await AssertProblemAsync(
            response,
            HttpStatusCode.NotFound,
            "urn:dsc:review-commission:invitation-not-found"
        );
    }

    [Fact]
    public async Task AnsweringTwiceReturns409AlreadyAnswered()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);

        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        await RespondOkAsync(invited.Id, "accept");

        using var secondAccept = await PostActionAsync(invited.Id, "accept");
        using var rejectAfterAccept = await PostActionAsync(invited.Id, "reject");

        await AssertProblemAsync(
            secondAccept,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:invitation-already-answered"
        );
        await AssertProblemAsync(
            rejectAfterAccept,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:invitation-already-answered"
        );
    }

    [Theory]
    [InlineData("accept")]
    [InlineData("reject")]
    public async Task OverdueInvitationCannotBeAnsweredEvenBeforeDailyProcess(string action)
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);

        Clock.Now = InitialNow.AddDays(7);
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");

        using var response = await PostActionAsync(invited.Id, action);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:invitation-expired"
        );

        await using var scope = app.Services.CreateAsyncScope();
        var members = await scope
            .ServiceProvider.GetRequiredService<IReviewCommissionRepository>()
            .ListMemberPersonIdsAsync(CancellationToken.None);
        Assert.Empty(members);
    }

    [Fact]
    public async Task SimultaneousAcceptAndRejectKeepOnlyTheFirst()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);

        using var acceptClient = CreateClient(AnaUser, AnaEligible, "SCOUT_LEADER");
        using var rejectClient = CreateClient(AnaUser, AnaEligible, "SCOUT_LEADER");

        var responses = await Task.WhenAll(
            acceptClient.PostAsync($"{InvitationsPath}/{invited.Id}/accept", null),
            rejectClient.PostAsync($"{InvitationsPath}/{invited.Id}/reject", null)
        );
        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            var conflict = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
            await AssertProblemAsync(
                conflict,
                HttpStatusCode.Conflict,
                "urn:dsc:review-commission:invitation-already-answered"
            );
        }
        finally
        {
            foreach (var r in responses)
                r.Dispose();
        }

        AuthenticateManager();
        using var membersResponse = await client.GetAsync(MembersPath);
        var members = Deserialize<MembershipItem[]>(
            await membersResponse.Content.ReadAsStringAsync()
        );
        var saved = Assert.Single(members);
        Assert.Equal(2, saved.Changes.Length);
        Assert.Equal(saved.Status, saved.Changes.Last().Status);
    }

    [Theory]
    [InlineData("IM III")]
    [InlineData("ASESOR_PERSONAL_FORMACION")]
    public async Task AcceptingWithoutARequiredLevelCancelsTheInvitationForGood(string levelCode)
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);
        await WithdrawAsync(AnaEligible, levelCode);

        Clock.Now = InitialNow.AddDays(1);
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        await AssertCancelledAsync(invited.Id, "accept");

        Assert.Empty(await GetMyInvitationsAsync());
        var saved = Assert.Single(await GetMembersAsync());
        Assert.Equal("CANCELLED", saved.Status);
        var change = saved.Changes[^1];
        Assert.Equal(
            ("CANCELLED", AnaEligible, Clock.Now.UtcDateTime),
            (change.Status, change.ChangedBy!.PersonId, change.ChangedAt)
        );
        Assert.False(string.IsNullOrWhiteSpace(change.Reason));

        await GrantAsync(AnaEligible, levelCode);
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        await AssertCancelledAsync(invited.Id, "accept");
        await AssertCancelledAsync(invited.Id, "reject");
        Assert.Equal(2, Assert.Single(await GetMembersAsync()).Changes.Length);

        var reinvited = await InviteOkAsync(AnaEligible);
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        Assert.Equal("ACCEPTED", (await RespondOkAsync(reinvited.Id, "accept")).Status);
    }

    [Fact]
    public async Task RejectingDoesNotRequireTheLevels()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);
        await WithdrawAsync(AnaEligible, "IM III");

        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var rejected = await RespondOkAsync(invited.Id, "reject");

        Assert.Equal("REJECTED", rejected.Status);
        Assert.Null(rejected.Changes[^1].Reason);
    }

    [Fact]
    public async Task SimultaneousAnswersWithoutTheLevelsCloseTheInvitationOnce()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);
        await WithdrawAsync(AnaEligible, "IM III");
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");

        var responses = await Task.WhenAll(
            Enumerable
                .Range(0, 6)
                .Select(i => PostActionAsync(invited.Id, i % 2 == 0 ? "accept" : "reject"))
        );

        var saved = Assert.Single(await GetMembersAsync());
        Assert.Equal(2, saved.Changes.Length);
        Assert.Equal(saved.Status, saved.Changes[^1].Status);
        Assert.Contains(saved.Status, new[] { "CANCELLED", "REJECTED" });
        Assert.Equal(
            saved.Status == "REJECTED" ? 1 : 0,
            responses.Count(r => r.StatusCode == HttpStatusCode.OK)
        );
        Assert.All(
            responses.Where(r => r.StatusCode != HttpStatusCode.OK),
            r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode)
        );
    }

    [Fact]
    public async Task ALevelWithdrawnWhileTheAcceptanceWaitsForTheInvitationStillCancelsIt()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);
        await using var otherDb = OpenSeparateDb();
        await using var transaction = await otherDb.Database.BeginTransactionAsync();
        await new ReviewCommissionRepository(otherDb).FindForUpdateAsync(
            invited.Id,
            CancellationToken.None
        );

        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var accepting = PostActionAsync(invited.Id, "accept");
        await Task.Delay(300);
        Assert.False(accepting.IsCompleted);
        await WithdrawAsync(AnaEligible, "IM III");
        await transaction.CommitAsync();

        using var response = await accepting;
        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:invitation-cancelled"
        );
        Assert.Equal("CANCELLED", Assert.Single(await GetMembersAsync()).Status);
    }

    private async Task AssertCancelledAsync(long id, string action)
    {
        using var response = await PostActionAsync(id, action);
        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:invitation-cancelled"
        );
    }

    private async Task<MembershipItem[]> GetMembersAsync()
    {
        AuthenticateManager();
        using var response = await client.GetAsync(MembersPath);
        return Deserialize<MembershipItem[]>(await response.Content.ReadAsStringAsync());
    }

    private Task WithdrawAsync(long personId, string levelCode) =>
        db.Database.ExecuteSqlAsync(
            $"""
            UPDATE scout_leader_training_level
            SET withdrawn_at = now(), withdrawn_by_user_id = {MartaManagerUser}, withdrawal_reason = 'Error'
            WHERE person_id = {personId} AND withdrawn_at IS NULL
                AND training_level_id = (SELECT id FROM training_level WHERE code = {levelCode})
            """
        );

    private Task GrantAsync(long personId, string levelCode) =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO scout_leader_training_level
                (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at)
            SELECT {personId}, id, 'MANUAL_REGISTRATION', DATE '2024-03-01', {MartaManagerUser}, now()
            FROM training_level WHERE code = {levelCode}
            """
        );

    [Fact]
    public async Task EndpointsRequireAuthenticationWithUserAndPersonClaims()
    {
        ClearAuthentication();
        using var anonList = await client.GetAsync(MyInvitationsPath);
        using var anonAccept = await PostActionAsync(1, "accept");
        using var anonReject = await PostActionAsync(1, "reject");
        Assert.All(
            [anonList, anonAccept, anonReject],
            r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode)
        );

        Authenticate(AnaUser, null, "SCOUT_LEADER");
        using var noPersonList = await client.GetAsync(MyInvitationsPath);
        using var noPersonAccept = await PostActionAsync(1, "accept");
        await AssertProblemAsync(
            noPersonList,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
        await AssertProblemAsync(
            noPersonAccept,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    private async Task<MembershipItem[]> GetMyInvitationsAsync()
    {
        using var response = await client.GetAsync(MyInvitationsPath);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return Deserialize<MembershipItem[]>(body);
    }

    private Task<HttpResponseMessage> PostActionAsync(long id, string action) =>
        client.PostAsync($"{InvitationsPath}/{id}/{action}", null);

    private async Task<MembershipItem> RespondOkAsync(long id, string action)
    {
        using var response = await PostActionAsync(id, action);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return Deserialize<MembershipItem>(body);
    }
}
