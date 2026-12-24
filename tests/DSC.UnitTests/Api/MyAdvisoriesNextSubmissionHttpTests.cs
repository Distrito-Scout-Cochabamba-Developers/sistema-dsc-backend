using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 2")]
public class MyAdvisoriesNextSubmissionHttpTests(RequirementsPostgres postgres)
    : ThirdSubmissionHttpHost(postgres)
{
    private sealed record MyAdvisoryItem(
        long Id,
        string Status,
        NextSubmissionItem? NextSubmission
    );

    [Fact]
    public async Task FollowsTheBookletUntilTheThirdSubmissionIsApproved()
    {
        await MemberAsync(Hugo);
        var booklet = await AdvisedBookletAsync();
        await AssertNextAsync(new(1, 1, true));

        var first = await SubmittedAsync(booklet.Id);
        await AssertNextAsync(null);
        await AnswerAsync(Hugo, "accept");
        await ReviewedAsync(first);
        await AssertNextAsync(new(2, 1, true));

        await ReviewedAsync(await SubmittedAsync(booklet.Id, number: 2));
        await AssertNextAsync(new(2, 2, true));
        await ReviewedAsync(await SubmittedAsync(booklet.Id, number: 2, version: 2), "APPROVED");
        await AssertNextAsync(new(3, 1, true));

        var third = await ThirdAsync(booklet.Id, 1);
        await AssertNextAsync(null);
        await ReviewedAsync(third, "APPROVED");
        await AssertNextAsync(null);
    }

    [Fact]
    public async Task IsNullUnlessTheAdvisoryIsAccepted()
    {
        await SetBranchAsync("CUBS");
        var booklet = await StartAsync(beto);
        await AssertNextAsync(null, "REQUESTED");
        await ActAsync(beto, booklet.Advisory!.Id, "reject");
        await AssertNextAsync(null, "REJECTED");

        var second = await RequestAsync(booklet.Id, beto);
        await ActAsync(beto, second.Id, "accept");
        await ActAsync(beto, second.Id, "terminate");
        var third = await RequestAsync(booklet.Id, beto);
        await ActAsync(beto, third.Id, "accept");

        Assert.Equal(
            [
                new(third.Id, "ACCEPTED", new(1, 1, true)),
                new(second.Id, "TERMINATED", null),
                new(booklet.Advisory.Id, "REJECTED", null),
            ],
            await MineAsync()
        );
    }

    [Theory]
    [InlineData("LEVEL_CONFIRMED")]
    [InlineData("NOT_APPROVED")]
    public async Task IsNullWhenTheBookletIsClosed(string status)
    {
        var booklet = await AdvisedBookletAsync();
        await SetBookletStatusAsync(booklet.Id, status);

        await AssertNextAsync(null);
    }

    [Fact]
    public async Task IsNullUntilTheLeaderUpdatesTheRejectedBranch()
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);
        using (
            var report = await client.PostAsJsonAsync(
                $"{Booklets}/{booklet.Id}/incorrect-branch",
                new { branchCode = "CUBS" }
            )
        )
            Assert.Equal(HttpStatusCode.NoContent, report.StatusCode);
        await AssertNextAsync(null);

        await SetBranchAsync("SCOUTS");
        await AssertNextAsync(new(1, 1, true));
    }

    [Fact]
    public async Task IsNullUntilTheLeaderHasABranchForTheFirstSubmission()
    {
        await AdvisedBookletAsync(branchCode: null);
        await AssertNextAsync(null);

        await SetBranchAsync("CUBS");
        await AssertNextAsync(new(1, 1, true));
    }

    [Fact]
    public async Task LaterSubmissionsDoNotNeedACurrentBranch()
    {
        await ReadyForThirdAsync();
        await db.Database.ExecuteSqlAsync($"DELETE FROM scout_affiliation WHERE person_id = {ana}");

        await AssertNextAsync(new(3, 1, true));
    }

    [Fact]
    public async Task OtherResponsesKeepTheirContract()
    {
        await AdvisedBookletAsync();

        Authenticate(Eva, TrainingManager);
        var advisory = Assert.Single(await GetAsync<JsonElement[]>(Advisories));
        Assert.False(advisory.TryGetProperty("nextSubmission", out _));
        Authenticate(beto);
        var mine = Assert.Single(await GetAsync<JsonElement[]>(MyAdvisories));
        Assert.Empty(
            advisory
                .EnumerateObject()
                .Select(p => p.Name)
                .Except(mine.EnumerateObject().Select(p => p.Name))
        );
    }

    private async Task<MyAdvisoryItem[]> MineAsync()
    {
        Authenticate(beto);
        return await GetAsync<MyAdvisoryItem[]>(MyAdvisories);
    }

    private async Task AssertNextAsync(NextSubmissionItem? expected, string status = "ACCEPTED")
    {
        var advisory = Assert.Single(await MineAsync());
        Assert.Equal((status, expected), (advisory.Status, advisory.NextSubmission));
    }
}
