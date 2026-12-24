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
        NextSubmissionItem? NextSubmission,
        string? SubmissionBlocker = null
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
    public async Task IsBlockedUntilTheLeaderUpdatesTheRejectedBranch()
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
        await AssertBlockedAsync(booklet.Id, "BRANCH_UPDATE_PENDING");

        await SetBranchAsync("SCOUTS");
        await AssertUnblockedAsync(booklet.Id, new(1, 1, true));
    }

    [Fact]
    public async Task IsBlockedUntilTheLeaderHasABranchForTheFirstSubmission()
    {
        var booklet = await AdvisedBookletAsync(branchCode: null);
        await AssertBlockedAsync(booklet.Id, "BRANCH_MISSING");

        await SetBranchAsync("CUBS");
        await AssertUnblockedAsync(booklet.Id, new(1, 1, true));
    }

    [Fact]
    public async Task NothingIsBlockedWithoutAnAcceptedAdvisory()
    {
        var booklet = await AdvisedBookletAsync(branchCode: null);
        await ActAsync(beto, booklet.Advisory!.Id, "terminate");

        await AssertNextAsync(null, "TERMINATED");
        Assert.Null((await BookletAsync(booklet.Id)).SubmissionBlocker);
    }

    [Fact]
    public async Task LaterSubmissionsUseTheConfirmedBranch()
    {
        var booklet = await ReadyForThirdAsync();
        var confirmed = booklet.Branch!.Code;
        await db.Database.ExecuteSqlAsync($"DELETE FROM scout_affiliation WHERE person_id = {ana}");

        await AssertUnblockedAsync(booklet.Id, new(3, 1, true));
        await ReviewedAsync(await ThirdAsync(booklet.Id, 1));
        await SetBranchAsync(confirmed == "ROVERS" ? "CUBS" : "ROVERS");
        await AssertUnblockedAsync(booklet.Id, new(3, 2, true));
        await ThirdAsync(booklet.Id, 2);

        Assert.Equal(confirmed, (await BookletAsync(booklet.Id)).Branch!.Code);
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

    private async Task AssertBlockedAsync(long bookletId, string blocker)
    {
        var advisory = Assert.Single(await MineAsync());
        Assert.Equal((null, blocker), (advisory.NextSubmission, advisory.SubmissionBlocker));
        Assert.Equal(blocker, (await BookletAsync(bookletId)).SubmissionBlocker);
    }

    private async Task AssertUnblockedAsync(long bookletId, NextSubmissionItem expected)
    {
        await AssertNextAsync(expected);
        var booklet = await BookletAsync(bookletId);
        Assert.Equal((expected, null), (booklet.NextSubmission, booklet.SubmissionBlocker));
    }

    private async Task AssertNextAsync(NextSubmissionItem? expected, string status = "ACCEPTED")
    {
        var advisory = Assert.Single(await MineAsync());
        Assert.Equal(new(advisory.Id, status, expected), advisory);
    }
}
