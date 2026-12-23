using System.Net;
using System.Net.Http.Json;
using System.Text;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 3")]
public class BranchHistoryHttpTests(RequirementsPostgres postgres) : BranchHistoryHttpHost(postgres)
{
    [Fact]
    public async Task WithoutToken_Gets401()
    {
        using var response = await client.GetAsync(HistoryPath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SessionWithoutPerson_Gets403()
    {
        Authenticate(personId: null);

        using var response = await client.GetAsync(HistoryPath);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    [Fact]
    public async Task History_ListsCurrentRecordsFirstThenByStartDateDescending()
    {
        Authenticate(ana);
        var oldest = await CreateAsync(Write("CUBS", "2015-01-01", "2016-12-31"));
        var current = await CreateAsync(Write("ROVERS", "2010-01-01", null, isPrimary: false));
        var newest = await CreateAsync(Write("SCOUTS", "2018-01-01", "2019-12-31"));

        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);

        Assert.Equal([current.Id, newest.Id, oldest.Id], history!.Records.Select(r => r.Id));
        Assert.Null(history.CurrentBranch);
    }

    [Theory]
    [InlineData("2026-06-15", null)]
    [InlineData("2020-03-01", "2026-06-15")]
    public async Task Create_WithFutureDates_Gets400InvalidDates(string startDate, string? endDate)
    {
        Authenticate(ana);

        using var response = await client.PostAsJsonAsync(
            HistoryPath,
            Write(startDate: startDate, endDate: endDate)
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:branch-history:invalid-dates"
        );
    }

    [Fact]
    public async Task Create_StartingTodayInBolivia_IsAccepted()
    {
        Authenticate(ana);

        var created = await CreateAsync(Write(startDate: "2026-06-14", endDate: "2026-06-14"));

        Assert.Equal("2026-06-14", created.EndDate);
        Assert.False(created.IsCurrent);
    }

    [Fact]
    public async Task Create_CurrentNonPrimaryAlongsideThePrimary_IsAccepted()
    {
        Authenticate(ana);
        await CreateAsync(Write("SCOUTS"));

        var support = await CreateAsync(Write("ROVERS", isPrimary: false));

        Assert.True(support.IsCurrent);
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal("SCOUTS", history!.CurrentBranch!.Code);
    }

    public static TheoryData<string> InvalidPayloads =>
        new()
        {
            """{"branchCode":"SCOUTS","positionId":1,"startDate":"2020-01-01","isPrimary":true}""",
            """{"scoutGroupId":1,"branchCode":"BEAVERS","positionId":1,"startDate":"2020-01-01","isPrimary":true}""",
            """{"scoutGroupId":999999,"branchCode":"SCOUTS","positionId":1,"startDate":"2020-01-01","isPrimary":true}""",
            """{"scoutGroupId":1,"branchCode":"SCOUTS","positionId":9999,"startDate":"2020-01-01","isPrimary":true}""",
            """{"scoutGroupId":1,"branchCode":"SCOUTS","positionId":1,"isPrimary":true}""",
        };

    [Theory]
    [MemberData(nameof(InvalidPayloads))]
    public async Task Create_WithMissingOrUnknownFields_Gets400(string template)
    {
        Authenticate(ana);
        var json = template
            .Replace("\"scoutGroupId\":1,", $"\"scoutGroupId\":{groupId},")
            .Replace("\"positionId\":1,", $"\"positionId\":{leaderPositionId},");

        using var response = await client.PostAsync(
            HistoryPath,
            new StringContent(json, Encoding.UTF8, "application/json")
        );

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, type: null);
    }

    [Fact]
    public async Task Update_CorrectsAnOwnRecord()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write("SCOUTS", "2020-03-01"));

        using var response = await client.PutAsJsonAsync(
            $"{HistoryPath}/{record.Id}",
            Write("VENTURERS", "2019-02-01", "2021-12-31")
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<RecordItem>())!;
        Assert.Equal(
            record with
            {
                BranchCode = "VENTURERS",
                BranchName = "Pioneros",
                StartDate = "2019-02-01",
                EndDate = "2021-12-31",
                IsCurrent = false,
            },
            updated
        );
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Null(history!.CurrentBranch);
        Assert.Equal([updated], history.Records);
    }

    [Fact]
    public async Task Update_KeepingTheOnlyCurrentPrimary_IsAccepted()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write("SCOUTS"));

        using var response = await client.PutAsJsonAsync(
            $"{HistoryPath}/{record.Id}",
            Write("ROVERS")
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Update_TurningARecordIntoASecondCurrentPrimary_Gets409()
    {
        Authenticate(ana);
        await CreateAsync(Write("SCOUTS"));
        var closed = await CreateAsync(Write("CUBS", "2015-01-01", "2016-12-31"));

        using var response = await client.PutAsJsonAsync(
            $"{HistoryPath}/{closed.Id}",
            Write("CUBS", "2015-01-01", null)
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:branch-history:current-primary-exists"
        );
    }

    [Fact]
    public async Task Close_EndsTheCurrentRecordAndClearsTheCurrentBranch()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write());

        using var response = await client.PostAsJsonAsync(
            $"{HistoryPath}/{record.Id}/close",
            new { endDate = "2026-06-14" }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var closed = (await response.Content.ReadFromJsonAsync<RecordItem>())!;
        Assert.Equal(record with { EndDate = "2026-06-14", IsCurrent = false }, closed);
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Null(history!.CurrentBranch);
    }

    [Theory]
    [InlineData("2020-02-28")]
    [InlineData("2026-06-15")]
    public async Task Close_WithEndBeforeStartOrInTheFuture_Gets400InvalidDates(string endDate)
    {
        Authenticate(ana);
        var record = await CreateAsync(Write(startDate: "2020-03-01"));

        using var response = await client.PostAsJsonAsync(
            $"{HistoryPath}/{record.Id}/close",
            new { endDate }
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:branch-history:invalid-dates"
        );
    }

    [Fact]
    public async Task Close_AnAlreadyClosedRecord_Gets409AlreadyClosed()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write(startDate: "2020-03-01", endDate: "2021-03-01"));

        using var response = await client.PostAsJsonAsync(
            $"{HistoryPath}/{record.Id}/close",
            new { endDate = "2022-03-01" }
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:branch-history:already-closed"
        );
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal("2021-03-01", history!.Records.Single().EndDate);
    }

    [Fact]
    public async Task Close_WithoutEndDate_Gets400()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write());

        using var response = await client.PostAsJsonAsync(
            $"{HistoryPath}/{record.Id}/close",
            new { }
        );

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, type: null);
    }

    [Fact]
    public async Task UnknownRecord_Gets404()
    {
        Authenticate(ana);

        using var put = await client.PutAsJsonAsync($"{HistoryPath}/999999", Write());
        using var close = await client.PostAsJsonAsync(
            $"{HistoryPath}/999999/close",
            new { endDate = "2026-06-14" }
        );

        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, close.StatusCode);
    }
}
