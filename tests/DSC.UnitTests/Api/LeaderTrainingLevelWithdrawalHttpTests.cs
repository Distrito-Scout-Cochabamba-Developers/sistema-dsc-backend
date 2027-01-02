using System.Net;
using System.Net.Http.Json;
using System.Text;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>Seam: <c>POST /api/v1/leaders/{personId}/training-levels/{id}/withdrawal</c>.</summary>
[Collection("Training requirements PostgreSQL 6")]
public sealed class LeaderTrainingLevelWithdrawalHttpTests(RequirementsPostgres postgres)
    : ReviewCommissionHttpHost(postgres)
{
    private const long MissingPerson = 899;
    private const long MissingGrant = 999_999;
    private const string Reason = "Registrado por error";

    private sealed record WithdrawalItem(
        string Reason,
        DateTimeOffset WithdrawnAt,
        PersonItem WithdrawnBy
    );

    private sealed record LevelItem(
        long Id,
        string LevelCode,
        DateTimeOffset GrantedAt,
        bool Current,
        WithdrawalItem? Withdrawal
    );

    private sealed record EligibilityItem(bool Eligible, string[] MissingLevelCodes);

    [Fact]
    public async Task WithdrawnLevelKeepsReasonWhoAndWhenAndStopsCountingForEligibility()
    {
        AuthenticateCoordinator();
        var level = await ImIIIOfAsync(AnaEligible);
        Assert.True((await EligibilityAsync(AnaEligible)).Eligible);

        using var response = await WithdrawAsync(client, AnaEligible, level.Id, $"  {Reason}  ");

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var withdrawn = Deserialize<LevelItem>(body);
        Assert.Equal(
            level with
            {
                Current = false,
                Withdrawal = new(Reason, InitialNow, new(OscarCoordinatorPerson, "Óscar Vidal")),
            },
            withdrawn
        );
        Assert.Equal(withdrawn, await ImIIIOfAsync(AnaEligible));
        var eligibility = await EligibilityAsync(AnaEligible);
        Assert.False(eligibility.Eligible);
        Assert.Equal(["IM III"], eligibility.MissingLevelCodes);
    }

    public static TheoryData<string?, string> InvalidReasons =>
        new()
        {
            { null, "urn:dsc:training-level:withdrawal-reason-required" },
            { "   ", "urn:dsc:training-level:withdrawal-reason-required" },
            { new string('a', 256), "urn:dsc:training-level:withdrawal-reason-too-long" },
        };

    [Theory]
    [MemberData(nameof(InvalidReasons))]
    public async Task AnInvalidReasonIsRejectedAndTheLevelStaysCurrent(string? reason, string type)
    {
        AuthenticateManager();
        var level = await ImIIIOfAsync(AnaEligible);

        using var response = await WithdrawAsync(client, AnaEligible, level.Id, reason);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, type);
        Assert.Equal(level, await ImIIIOfAsync(AnaEligible));
    }

    [Fact]
    public async Task ARequestWithoutBodyIsRejectedForLackOfReason()
    {
        AuthenticateManager();
        var level = await ImIIIOfAsync(AnaEligible);

        using var response = await client.PostAsync(
            $"{LevelsPath(AnaEligible)}/{level.Id}/withdrawal",
            null
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:training-level:withdrawal-reason-required"
        );
    }

    [Fact]
    public async Task TheReasonLimitAppliesAfterTrimming()
    {
        AuthenticateManager();
        var level = await ImIIIOfAsync(AnaEligible);
        var longest = new string('a', 255);

        using var response = await WithdrawAsync(client, AnaEligible, level.Id, $"  {longest}  ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(longest, (await ImIIIOfAsync(AnaEligible)).Withdrawal!.Reason);
    }

    [Fact]
    public async Task AWithdrawnLevelKeepsItsFirstWithdrawal()
    {
        AuthenticateManager();
        var level = await ImIIIOfAsync(SofiaWithdrawnImIII);

        using var response = await WithdrawAsync(client, SofiaWithdrawnImIII, level.Id, Reason);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:training-level:already-withdrawn"
        );
        Assert.Equal(level, await ImIIIOfAsync(SofiaWithdrawnImIII));
    }

    [Fact]
    public async Task OfTwoSimultaneousWithdrawalsOnlyTheFirstIsKept()
    {
        AuthenticateManager();
        var level = await ImIIIOfAsync(AnaEligible);
        using var manager = CreateClient(
            MartaManagerUser,
            MartaManagerPerson,
            "DISTRICT_TRAINING_MANAGER"
        );
        using var coordinator = CreateClient(
            OscarCoordinatorUser,
            OscarCoordinatorPerson,
            "ADULT_RESOURCES_COORDINATOR"
        );
        await using var otherDb = OpenSeparateDb();
        await using var transaction = await otherDb.Database.BeginTransactionAsync();
        await otherDb.Database.ExecuteSqlAsync(
            $"SELECT id FROM scout_leader_training_level WHERE id = {level.Id} FOR UPDATE"
        );

        var first = WithdrawAsync(manager, AnaEligible, level.Id, "Primer motivo");
        await db.WaitForBlockedAsync(1);
        var second = WithdrawAsync(coordinator, AnaEligible, level.Id, "Segundo motivo");
        await db.WaitForBlockedAsync(2);
        await transaction.CommitAsync();

        using var kept = await first;
        using var rejected = await second;
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        await AssertProblemAsync(
            rejected,
            HttpStatusCode.Conflict,
            "urn:dsc:training-level:already-withdrawn"
        );
        Assert.Equal(
            new WithdrawalItem("Primer motivo", InitialNow, new(MartaManagerPerson, "Marta Soria")),
            (await ImIIIOfAsync(AnaEligible)).Withdrawal
        );
    }

    [Fact]
    public async Task AnUnknownLevelOrOneOfAnotherLeaderIsNotFound()
    {
        AuthenticateManager();
        var ofAnotherLeader = await ImIIIOfAsync(LuisEligible);

        foreach (var id in new[] { MissingGrant, ofAnotherLeader.Id })
        {
            using var response = await WithdrawAsync(client, AnaEligible, id, Reason);
            await AssertProblemAsync(
                response,
                HttpStatusCode.NotFound,
                "urn:dsc:training-level:grant-not-found"
            );
        }
        Assert.True((await ImIIIOfAsync(LuisEligible)).Current);
    }

    [Fact]
    public async Task AnUnknownLeaderIsNotFound()
    {
        AuthenticateManager();

        using var response = await WithdrawAsync(client, MissingPerson, MissingGrant, Reason);

        await AssertProblemAsync(
            response,
            HttpStatusCode.NotFound,
            "urn:dsc:training-history:leader-not-found"
        );
    }

    [Theory]
    [InlineData("DISTRICT_SECRETARY")]
    [InlineData("ADMIN")]
    [InlineData("SCOUT_LEADER")]
    public async Task OtherRolesAreForbiddenBeforeAnyOtherCheck(string role)
    {
        AuthenticateManager();
        var level = await ImIIIOfAsync(AnaEligible);
        Authenticate(AnaUser, AnaEligible, role);

        using var existing = await WithdrawAsync(client, AnaEligible, level.Id, Reason);
        using var missing = await WithdrawAsync(client, MissingPerson, MissingGrant, null);

        foreach (var response in new[] { existing, missing })
            await AssertProblemAsync(
                response,
                HttpStatusCode.Forbidden,
                "urn:dsc:authorization:forbidden"
            );
        AuthenticateManager();
        Assert.True((await ImIIIOfAsync(AnaEligible)).Current);
    }

    [Theory]
    [InlineData("{ no es JSON")]
    [InlineData(null)]
    public async Task OtherRolesAreForbiddenEvenWithAnUnreadableOrMissingBody(string? body)
    {
        Authenticate(AnaUser, AnaEligible, "SCOUT_LEADER");
        using var content = body is null
            ? null
            : new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(
            $"{LevelsPath(AnaEligible)}/{MissingGrant}/withdrawal",
            content
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    [Fact]
    public async Task AnonymousIsUnauthorized()
    {
        using var response = await WithdrawAsync(client, AnaEligible, MissingGrant, Reason);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static Task<HttpResponseMessage> WithdrawAsync(
        HttpClient http,
        long personId,
        long grantId,
        string? reason
    ) => http.PostAsJsonAsync($"{LevelsPath(personId)}/{grantId}/withdrawal", new { reason });

    private static string LevelsPath(long personId) =>
        $"/api/v1/leaders/{personId}/training-levels";

    private async Task<LevelItem> ImIIIOfAsync(long personId) =>
        (await client.GetFromJsonAsync<LevelItem[]>(LevelsPath(personId)))!.Single(l =>
            l.LevelCode == "IM III"
        );

    private async Task<EligibilityItem> EligibilityAsync(long personId) =>
        (
            await client.GetFromJsonAsync<EligibilityItem>(
                $"/api/v1/leaders/{personId}/training-advisor-eligibility"
            )
        )!;
}
