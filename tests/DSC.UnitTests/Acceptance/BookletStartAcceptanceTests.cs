using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Api;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 2")]
public class BookletStartAcceptanceTests(RequirementsPostgres postgres) : BookletHttpHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: Nivel IM I-II")]
    public async Task Scenario1_FirstLevelIsAutomatic()
    {
        Authenticate(ana);
        Assert.Equal("IM I-II", (await GetAsync<MyBookletsItem>(MyBooklets)).Start.LevelCode);
        var started = await StartAsync(beto);
        Assert.Equal("IM I-II", (await BookletAsync(started.Id)).LevelCode);
    }

    [Fact(DisplayName = "Escenario 2: Nivel IM III")]
    public async Task Scenario2_NextLevelIsAutomatic()
    {
        await GrantAsync(ana, "IM I-II");
        var started = await StartAsync(beto);
        Assert.Equal("IM III", (await BookletAsync(started.Id)).LevelCode);
    }

    [Fact(DisplayName = "Escenario 3: Nivel ya completo")]
    public async Task Scenario3_CompletedLeaderCannotStart()
    {
        Authenticate(beto);
        using var response = await client.PostAsJsonAsync(
            MyBooklets,
            new { advisorPersonId = Carla }
        );
        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:booklet:level-completed"
        );
        Assert.Empty((await GetAsync<MyBookletsItem>(MyBooklets)).Booklets);
    }

    [Fact(DisplayName = "Escenario 4: Cuadernillo activo sin tercer envío")]
    public async Task Scenario4_ThirdSubmissionRequired()
    {
        var first = await StartAsync(beto);
        await ActAsync(beto, first.Advisory!.Id, "accept");
        Authenticate(ana);
        using var response = await client.PostAsJsonAsync(
            MyBooklets,
            new { advisorPersonId = Carla }
        );
        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:booklet:third-submission-required"
        );
        Assert.Equal(
            first.Id,
            Assert.Single((await GetAsync<MyBookletsItem>(MyBooklets)).Booklets).Id
        );
    }

    [Fact(DisplayName = "Escenario 5: Dos cuadernillos activos")]
    public async Task Scenario5_TwoActiveBooklets()
    {
        var first = await StartAsync(beto);
        await ActAsync(beto, first.Advisory!.Id, "accept");
        // El tercer envío todavía no tiene endpoint.
        await SetBookletStatusAsync(first.Id, "THIRD_SUBMISSION_APPROVED");
        var second = await StartAsync(Carla);
        var mine = await GetAsync<MyBookletsItem>(MyBooklets);
        Assert.Equal(2, mine.Booklets.Length);
        Assert.Contains(
            mine.Booklets,
            b => b.Id == first.Id && b.Status == "THIRD_SUBMISSION_APPROVED"
        );
        Assert.Contains(
            mine.Booklets,
            b => b.Id == second.Id && b.LevelCode == "IM III" && b.Status == "AWAITING_ADVISOR"
        );
    }

    [Fact(DisplayName = "Escenario 6: Solo asesores elegibles")]
    public async Task Scenario6_OnlyEligibleAdvisorsExceptSelf()
    {
        const string advisors = "/api/v1/training-advisors";
        Authenticate(ana);
        Assert.Equal(
            new[] { beto, Carla }.Order(),
            (await GetAsync<PersonItem[]>(advisors)).Select(p => p.PersonId).Order()
        );
        Authenticate(beto);
        Assert.Equal(Carla, Assert.Single(await GetAsync<PersonItem[]>(advisors)).PersonId);
    }

    [Fact(DisplayName = "Escenario 7: Solicitud enviada")]
    public async Task Scenario7_AdvisorReceivesRequest()
    {
        var started = await StartAsync(beto);
        Assert.Equal("AWAITING_ADVISOR", (await BookletAsync(started.Id)).Status);
        Assert.Equal("ADVISORY_REQUESTED", Assert.Single(await NotificationsAsync(beto)).Type);
        var request = Assert.Single(await GetAsync<AdvisoryItem[]>(MyAdvisories));
        Assert.Equal(
            (started.Id, ana, "REQUESTED"),
            (request.BookletId, request.Leader.PersonId, request.Status)
        );
    }
}
