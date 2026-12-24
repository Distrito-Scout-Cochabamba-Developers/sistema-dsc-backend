using System.Net;
using System.Net.Http.Json;
using DSC.Application.Authorization;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 2")]
public sealed class ReviewCommissionInvitationsHttpTests(RequirementsPostgres postgres)
    : ReviewCommissionHttpHost(postgres)
{
    [Fact]
    public async Task InviteEligibleLeaderCreatesPendingMembershipAndNotifiesInvitee()
    {
        AuthenticateManager();

        var created = await InviteOkAsync(AnaEligible);

        Assert.Equal(new PersonItem(AnaEligible, "Ana Aramayo"), created.Person);
        Assert.Equal(ReviewCommissionMembershipStatus.Pending, created.Status);
        Assert.Equal(InitialNow.UtcDateTime, created.InvitedAt);
        Assert.Equal(InitialNow.UtcDateTime.AddDays(7), created.ExpiresAt);
        var change = Assert.Single(created.Changes);
        Assert.Equal(ReviewCommissionMembershipStatus.Pending, change.Status);
        Assert.Equal(new PersonItem(MartaManagerPerson, "Marta Soria"), change.ChangedBy);
        Assert.Equal(InitialNow.UtcDateTime, change.ChangedAt);
        Assert.Null(change.Reason);

        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var notifications = await client.GetFromJsonAsync<NotificationItem[]>(MyNotificationsPath);
        var notification = Assert.Single(notifications!);
        Assert.Equal(NotificationTypes.CommissionInvitation, notification.Type);
        Assert.Equal("/formacion/comision-revisora/invitacion", notification.Link);
        Assert.False(notification.IsRead);
    }

    [Theory]
    [InlineData(CarlosOnlyImIII)]
    [InlineData(EvaOnlyAdvisor)]
    [InlineData(SofiaWithdrawnImIII)]
    [InlineData(NonLeaderPerson)]
    [InlineData(999999)]
    public async Task InviteIneligibleOrUnknownPersonReturns400AndSendsNoNotification(long personId)
    {
        AuthenticateManager();

        using var response = await client.PostAsJsonAsync(InvitationsPath, new { personId });

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:review-commission:invitee-not-eligible"
        );
        Assert.Empty(db.Notifications);
    }

    [Theory]
    [InlineData("IM III")]
    [InlineData("ASESOR_PERSONAL_FORMACION")]
    public async Task WithdrawingEitherRequiredLevelRemovesTheLeaderFromCandidatesAndNewInvitations(
        string levelCode
    )
    {
        AuthenticateManager();
        Assert.Contains(await GetCandidatesAsync(), c => c.PersonId == AnaEligible);

        await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE scout_leader_training_level
            SET withdrawn_at = now(), withdrawn_by_user_id = {MartaManagerUser}, withdrawal_reason = 'Error'
            WHERE person_id = {AnaEligible}
                AND training_level_id = (SELECT id FROM training_level WHERE code = {levelCode})
            """
        );

        Assert.DoesNotContain(await GetCandidatesAsync(), c => c.PersonId == AnaEligible);
        using var response = await client.PostAsJsonAsync(
            InvitationsPath,
            new { personId = AnaEligible }
        );
        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:review-commission:invitee-not-eligible"
        );
        Assert.Empty(db.Notifications);
    }

    [Fact]
    public async Task InviteWithNonPositivePersonIdReturns400()
    {
        AuthenticateManager();

        using var response = await client.PostAsJsonAsync(InvitationsPath, new { personId = 0 });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, null);
    }

    [Fact]
    public async Task InviteAlreadyPendingLeaderReturns409WithoutDuplicatingNotification()
    {
        AuthenticateManager();
        await InviteOkAsync(AnaEligible);

        using var duplicate = await client.PostAsJsonAsync(
            InvitationsPath,
            new { personId = AnaEligible }
        );

        await AssertProblemAsync(
            duplicate,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:already-in-commission"
        );

        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var notifications = await client.GetFromJsonAsync<NotificationItem[]>(MyNotificationsPath);
        Assert.Single(notifications!);
    }

    [Fact]
    public async Task InviteAfterOverduePendingExpiresPreviousAndNotifiesAgain()
    {
        AuthenticateManager();
        var first = await InviteOkAsync(AnaEligible);

        Clock.Now = InitialNow.AddDays(7);
        var second = await InviteOkAsync(AnaEligible);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(ReviewCommissionMembershipStatus.Pending, second.Status);

        var members = await GetMembersAsync();
        Assert.Equal([second.Id, first.Id], members.Select(m => m.Id));
        Assert.Equal(ReviewCommissionMembershipStatus.Expired, members[1].Status);
        Assert.Null(members[1].Changes.Last().ChangedBy);

        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var notifications = await client.GetFromJsonAsync<NotificationItem[]>(MyNotificationsPath);
        Assert.Equal(2, notifications!.Length);
    }

    [Theory]
    [InlineData("SCOUT_LEADER")]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.DistrictSecretary)]
    [InlineData(SystemRoles.DistrictDirector)]
    [InlineData(SystemRoles.AdultResourcesCoordinator)]
    public async Task OnlyDistrictTrainingManagerCanInviteOrListCandidates(string role)
    {
        Authenticate(OscarCoordinatorUser, OscarCoordinatorPerson, role);

        using var invite = await client.PostAsJsonAsync(
            InvitationsPath,
            new { personId = AnaEligible }
        );
        using var candidates = await client.GetAsync(CandidatesPath);

        Assert.Equal(HttpStatusCode.Forbidden, invite.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, candidates.StatusCode);
    }

    [Fact]
    public async Task AnonymousRequestsAreUnauthorized()
    {
        ClearAuthentication();

        using var members = await client.GetAsync(MembersPath);
        using var candidates = await client.GetAsync(CandidatesPath);
        using var invite = await client.PostAsJsonAsync(
            InvitationsPath,
            new { personId = AnaEligible }
        );

        Assert.All(
            [members, candidates, invite],
            r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode)
        );
    }

    [Fact]
    public async Task MembersEndpointAllowsSupervisionRolesAndForbidsOthers()
    {
        AuthenticateManager();
        await InviteOkAsync(AnaEligible);
        Clock.Now = InitialNow.AddHours(1);
        await InviteOkAsync(LuisEligible);

        var asManager = await GetMembersAsync();
        Assert.Equal([LuisEligible, AnaEligible], asManager.Select(m => m.Person.PersonId));

        AuthenticateCoordinator();
        var asCoordinator = await GetMembersAsync();
        Assert.Equal([LuisEligible, AnaEligible], asCoordinator.Select(m => m.Person.PersonId));

        foreach (
            var role in new[]
            {
                "SCOUT_LEADER",
                SystemRoles.Admin,
                SystemRoles.DistrictSecretary,
                SystemRoles.DistrictDirector,
            }
        )
        {
            Authenticate(AnaUser, AnaEligible, role);
            using var response = await client.GetAsync(MembersPath);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task CandidatesListsEligibleNotCurrentlyOpenAndSupportsAccentInsensitiveSearch()
    {
        AuthenticateManager();

        var initial = await GetCandidatesAsync();
        Assert.Equal(
            [
                new CandidateItem(AnaEligible, "Ana Aramayo", "Grupo La Salle"),
                new CandidateItem(LuisEligible, "Luis Flores", "Grupo Tunari"),
                new CandidateItem(JosefinaEligiblePena, "Josefina Pena", "Grupo Tunari"),
                new CandidateItem(JoseEligiblePena, "José Peña Quiroga", null),
            ],
            initial
        );

        await InviteOkAsync(AnaEligible);

        var afterInvite = await GetCandidatesAsync();
        Assert.DoesNotContain(afterInvite, c => c.PersonId == AnaEligible);

        var withEnye = await GetCandidatesAsync("jose peña");
        Assert.Equal(JoseEligiblePena, Assert.Single(withEnye).PersonId);

        var withN = await GetCandidatesAsync("PENA");
        Assert.Equal(JosefinaEligiblePena, Assert.Single(withN).PersonId);

        Clock.Now = InitialNow.AddDays(7);
        var afterExpiry = await GetCandidatesAsync();
        Assert.Contains(afterExpiry, c => c.PersonId == AnaEligible);
    }

    [Fact]
    public async Task SimultaneousInvitationsOverHttpLeaveOnlyOneOpen()
    {
        var clients = Enumerable
            .Range(0, 4)
            .Select(_ =>
                CreateClient(
                    MartaManagerUser,
                    MartaManagerPerson,
                    BookletSupervisionRoles.DistrictTrainingManager
                )
            )
            .ToArray();
        try
        {
            var responses = await Task.WhenAll(
                clients.Select(c =>
                    c.PostAsJsonAsync(InvitationsPath, new { personId = AnaEligible })
                )
            );
            try
            {
                Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
                foreach (
                    var conflict in responses.Where(r => r.StatusCode != HttpStatusCode.Created)
                )
                    await AssertProblemAsync(
                        conflict,
                        HttpStatusCode.Conflict,
                        "urn:dsc:review-commission:already-in-commission"
                    );
            }
            finally
            {
                foreach (var r in responses)
                    r.Dispose();
            }
        }
        finally
        {
            foreach (var c in clients)
                c.Dispose();
        }
    }

    [Fact]
    public async Task ManagerWithoutUserIdClaimIsForbiddenWhenInviting()
    {
        Authenticate(null, MartaManagerPerson, BookletSupervisionRoles.DistrictTrainingManager);

        using var response = await client.PostAsJsonAsync(
            InvitationsPath,
            new { personId = AnaEligible }
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    private async Task<MembershipItem[]> GetMembersAsync()
    {
        using var response = await client.GetAsync(MembersPath);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return Deserialize<MembershipItem[]>(body);
    }

    private async Task<CandidateItem[]> GetCandidatesAsync(string? search = null)
    {
        var path = search is null
            ? CandidatesPath
            : $"{CandidatesPath}?search={Uri.EscapeDataString(search)}";
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return Deserialize<CandidateItem[]>(body);
    }
}

[Collection("Training requirements PostgreSQL 2")]
public sealed class ReviewCommissionCustomValidityHttpTests(RequirementsPostgres postgres)
    : ReviewCommissionHttpHost(postgres)
{
    protected override Dictionary<string, string?> ExtraConfiguration =>
        new() { ["ReviewCommission:InvitationValidityDays"] = "10" };

    [Fact]
    public async Task InviteHonorsConfiguredInvitationValidityDays()
    {
        AuthenticateManager();

        var created = await InviteOkAsync(AnaEligible);

        Assert.Equal(InitialNow.UtcDateTime.AddDays(10), created.ExpiresAt);
    }
}
