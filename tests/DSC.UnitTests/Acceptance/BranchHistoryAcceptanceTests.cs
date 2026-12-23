using System.Net;
using System.Net.Http.Json;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.UnitTests.Api;
using DSC.UnitTests.Application;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Acceptance;

/// <summary>Escenarios de aceptación de la historia 3.2 (#169) de punta a punta por HTTP.</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 3")]
public class BranchHistoryAcceptanceTests(RequirementsPostgres postgres)
    : BranchHistoryHttpHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: Alta de la rama actual")]
    public async Task Scenario1_AddingTheCurrentBranch()
    {
        Authenticate(ana);
        var before = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Null(before!.CurrentBranch);
        Assert.Empty(before.Records);

        using var response = await client.PostAsJsonAsync(
            HistoryPath,
            Write("SCOUTS", "2020-03-01", endDate: null)
        );

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<RecordItem>())!;
        Assert.Equal(
            new RecordItem(
                created.Id,
                groupId,
                "Tunari",
                "SCOUTS",
                "Exploradores",
                leaderPositionId,
                "Responsable de unidad",
                "2020-03-01",
                null,
                true,
                true
            ),
            created
        );
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal(new BranchItem("SCOUTS", "Exploradores"), history!.CurrentBranch);
        Assert.Equal([created], history.Records);
        Assert.Equal(
            new BranchDto("SCOUTS", "Exploradores"),
            await WithLeaderBranchQuery(q => q.GetCurrentBranchAsync(ana))
        );
    }

    [Fact(DisplayName = "Escenario 2: Cambio de rama")]
    public async Task Scenario2_ChangingBranch()
    {
        Authenticate(ana);
        var cubs = await CreateAsync(Write("CUBS", "2015-03-01"));
        Assert.Equal(
            new BranchItem("CUBS", "Lobatos"),
            (await client.GetFromJsonAsync<HistoryItem>(HistoryPath))!.CurrentBranch
        );

        using var close = await client.PostAsJsonAsync(
            $"{HistoryPath}/{cubs.Id}/close",
            new { endDate = "2024-01-31" }
        );
        using var create = await client.PostAsJsonAsync(
            HistoryPath,
            Write("ROVERS", "2024-02-01", endDate: null, isPrimary: true)
        );

        Assert.Equal(HttpStatusCode.OK, close.StatusCode);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var rovers = (await create.Content.ReadFromJsonAsync<RecordItem>())!;
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal(new BranchItem("ROVERS", "Rovers"), history!.CurrentBranch);
        Assert.Equal(
            [rovers, cubs with { EndDate = "2024-01-31", IsCurrent = false }],
            history.Records
        );
        Assert.Equal(
            new BranchDto("ROVERS", "Rovers"),
            await WithLeaderBranchQuery(q => q.GetCurrentBranchAsync(ana))
        );
        Assert.Equal(
            [new BranchDto("CUBS", "Lobatos")],
            await WithLeaderBranchQuery(q => q.GetPastBranchesAsync(ana))
        );
    }

    [Fact(DisplayName = "Escenario 3: Fechas inválidas")]
    public async Task Scenario3_InvalidDates()
    {
        Authenticate(ana);
        var saved = await CreateAsync(Write("SCOUTS", "2020-03-01"));

        using var create = await client.PostAsJsonAsync(
            HistoryPath,
            Write("CUBS", startDate: "2018-03-01", endDate: "2018-02-28", isPrimary: false)
        );
        using var update = await client.PutAsJsonAsync(
            $"{HistoryPath}/{saved.Id}",
            Write("SCOUTS", startDate: "2020-03-01", endDate: "2020-02-29")
        );

        await AssertProblemAsync(
            create,
            HttpStatusCode.BadRequest,
            "urn:dsc:branch-history:invalid-dates"
        );
        await AssertProblemAsync(
            update,
            HttpStatusCode.BadRequest,
            "urn:dsc:branch-history:invalid-dates"
        );
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal([saved], history!.Records);
        Assert.Equal(new BranchItem("SCOUTS", "Exploradores"), history.CurrentBranch);
    }

    [Fact(DisplayName = "Escenario 4: Dos registros principales actuales")]
    public async Task Scenario4_TwoCurrentPrimaryRecords()
    {
        Authenticate(ana);
        var current = await CreateAsync(Write("SCOUTS", "2020-03-01"));

        using var response = await client.PostAsJsonAsync(
            HistoryPath,
            Write("ROVERS", "2024-02-01", endDate: null, isPrimary: true)
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:branch-history:current-primary-exists"
        );
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal(new BranchItem("SCOUTS", "Exploradores"), history!.CurrentBranch);
        Assert.Equal([current], history.Records);
    }

    [Fact(DisplayName = "Escenario 5: Historial ajeno")]
    public async Task Scenario5_AnotherLeadersHistory()
    {
        Authenticate(beto);
        var betosRecord = await CreateAsync(Write("SCOUTS", "2020-03-01"));
        Authenticate(ana);

        using var put = await client.PutAsJsonAsync(
            $"{HistoryPath}/{betosRecord.Id}",
            Write("ROVERS", "2020-03-01")
        );
        using var close = await client.PostAsJsonAsync(
            $"{HistoryPath}/{betosRecord.Id}/close",
            new { endDate = "2026-06-14" }
        );

        await AssertProblemAsync(put, HttpStatusCode.Forbidden, "urn:dsc:authorization:forbidden");
        await AssertProblemAsync(
            close,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
        var anasView = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Empty(anasView!.Records);
        Assert.Null(anasView.CurrentBranch);
        Authenticate(beto);
        var betosView = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal([betosRecord], betosView!.Records);
        Assert.Equal(new BranchItem("SCOUTS", "Exploradores"), betosView.CurrentBranch);
    }

    private async Task<T> WithLeaderBranchQuery<T>(Func<ILeaderBranchQuery, Task<T>> query)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<ILeaderBranchQuery>());
    }
}
