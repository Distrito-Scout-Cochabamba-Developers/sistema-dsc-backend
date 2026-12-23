using System.Net;
using System.Net.Http.Json;
using DSC.Api.BackgroundJobs;
using DSC.UnitTests.Api;
using DSC.UnitTests.Application;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Acceptance;

[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 6")]
public class ReviewCommissionAcceptanceTests(RequirementsPostgres postgres)
    : ReviewCommissionHttpHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: Invitación")]
    public async Task Scenario1_EligibleLeaderReceivesInvitation()
    {
        AuthenticateManager();
        var candidates = await client.GetFromJsonAsync<CandidateItem[]>(CandidatesPath);
        var ana = Assert.Single(candidates!, c => c.PersonId == AnaEligible);
        var invitation = await InviteOkAsync(ana.PersonId);
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var notice = Assert.Single(
            (await client.GetFromJsonAsync<NotificationItem[]>(MyNotificationsPath))!
        );
        Assert.Equal("COMMISSION_INVITATION", notice.Type);
        var pending = Assert.Single(
            (await client.GetFromJsonAsync<MembershipItem[]>(MyInvitationsPath))!
        );
        Assert.Equal((invitation.Id, "PENDING"), (pending.Id, pending.Status));
    }

    [Fact(DisplayName = "Escenario 2: Dirigente no elegible")]
    public async Task Scenario2_NoInvitationWithoutImIII()
    {
        AuthenticateManager();
        using var response = await client.PostAsJsonAsync(
            InvitationsPath,
            new { personId = EvaOnlyAdvisor }
        );
        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:review-commission:invitee-not-eligible"
        );
        Assert.Empty((await client.GetFromJsonAsync<MembershipItem[]>(MembersPath))!);
    }

    [Fact(DisplayName = "Escenario 3: Aceptación")]
    public async Task Scenario3_AcceptedInvitationMakesMember()
    {
        AuthenticateManager();
        await InviteOkAsync(AnaEligible);
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        var invitation = Assert.Single(
            (await client.GetFromJsonAsync<MembershipItem[]>(MyInvitationsPath))!
        );
        using var response = await client.PostAsync(
            $"{InvitationsPath}/{invitation.Id}/accept",
            null
        );
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AuthenticateManager();
        var member = Assert.Single((await client.GetFromJsonAsync<MembershipItem[]>(MembersPath))!);
        Assert.Equal((AnaEligible, "ACCEPTED"), (member.Person.PersonId, member.Status));
    }

    [Fact(DisplayName = "Escenario 4: Vencimiento")]
    public async Task Scenario4_UnansweredInvitationExpiresAfterSevenDays()
    {
        AuthenticateManager();
        var invitation = await InviteOkAsync(LuisEligible);
        Clock.Now = InitialNow.AddDays(7);
        await app.Services.GetRequiredService<DailyAlertRunner>().RunAsync(CancellationToken.None);
        var expired = Assert.Single(
            (await client.GetFromJsonAsync<MembershipItem[]>(MembersPath))!
        );
        Assert.Equal((invitation.Id, "EXPIRED"), (expired.Id, expired.Status));
        Authenticate(LuisUser, LuisEligible, "SCOUT_LEADER");
        using var response = await client.PostAsync(
            $"{InvitationsPath}/{invitation.Id}/accept",
            null
        );
        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:invitation-expired"
        );
    }

    [Fact(DisplayName = "Escenario 6: Rol no autorizado")]
    public async Task Scenario6_SupervisionCannotInvite()
    {
        AuthenticateCoordinator();
        using var response = await client.PostAsJsonAsync(
            InvitationsPath,
            new { personId = AnaEligible }
        );
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AuthenticateManager();
        Assert.Empty((await client.GetFromJsonAsync<MembershipItem[]>(MembersPath))!);
    }
}
