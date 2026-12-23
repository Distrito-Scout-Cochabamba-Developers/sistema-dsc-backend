using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Api;

/// <summary>Cómo se libera el aviso de rama incorrecta: cambia la rama actual o el asesor lo retira.</summary>
[Collection("Training requirements PostgreSQL 4")]
public class IncorrectBranchHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    [Fact]
    public async Task CorrectingTheBranchAndGoingBackReleasesTheSubmission()
    {
        var (booklet, record) = await RejectedBookletAsync();

        await CorrectAsync(record.Id, Write("ROVERS"));
        await CorrectAsync(record.Id, Write("CUBS"));

        Assert.False((await BookletAsync(booklet.Id)).BranchUpdatePending);
        await SubmittedAsync(booklet.Id);
    }

    [Fact]
    public async Task ClosingTheBranchAndRegisteringItAgainReleasesTheSubmission()
    {
        var (booklet, record) = await RejectedBookletAsync();

        await CloseAsync(record.Id);
        var rovers = await CreateAsync(Write("ROVERS", startDate: "2027-03-01"));
        await CloseAsync(rovers.Id);
        await CreateAsync(Write("CUBS", startDate: "2027-03-01"));

        Assert.False((await BookletAsync(booklet.Id)).BranchUpdatePending);
        await SubmittedAsync(booklet.Id);
    }

    [Fact]
    public async Task HistoryChangesThatKeepTheCurrentBranchKeepTheNotice()
    {
        var (booklet, record) = await RejectedBookletAsync();

        await CreateAsync(Write("ROVERS", "2015-03-01", "2016-03-01"));
        var secondary = await CreateAsync(Write("SCOUTS", isPrimary: false));
        await CloseAsync(secondary.Id);
        await CorrectAsync(record.Id, Write("CUBS", "2021-03-01", scoutGroupId: OtherGroup));

        Assert.True((await BookletAsync(booklet.Id)).BranchUpdatePending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANoticeSimultaneousToTheChangeNeverOutlivesIt(bool changeFirst)
    {
        var booklet = await AdvisedBookletAsync();
        var record = Assert.Single((await HistoryAsync()).Records);
        Func<Task<HttpResponseMessage>> change = () =>
        {
            Authenticate(ana);
            return client.PutAsJsonAsync($"{HistoryPath}/{record.Id}", Write("ROVERS"));
        };
        Func<Task<HttpResponseMessage>> notice = () =>
        {
            Authenticate(beto);
            return ReportAsync(booklet.Id);
        };

        var responses = await CompeteForBookletAsync(
            booklet.Id,
            changeFirst ? [change, notice] : [notice, change]
        );

        Assert.Equal(
            changeFirst
                ? [HttpStatusCode.OK, HttpStatusCode.Conflict]
                : [HttpStatusCode.NoContent, HttpStatusCode.OK],
            responses.Select(r => r.StatusCode)
        );
        Assert.Equal(
            0,
            await ScalarAsync(
                "SELECT count(*) AS \"Value\" FROM booklet WHERE rejected_branch_id IS NOT NULL"
            )
        );
    }

    [Fact]
    public async Task TheAdvisorWithdrawsTheNoticeAndCanGiveItAgain()
    {
        var (booklet, _) = await RejectedBookletAsync();
        Authenticate(beto);

        // Retirarlo sin que haya aviso no cambia nada.
        foreach (var _ in Enumerable.Range(0, 2))
        {
            using var response = await WithdrawAsync(booklet.Id);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
        Assert.False((await BookletAsync(booklet.Id)).BranchUpdatePending);

        now = now.AddMinutes(1);
        Authenticate(beto);
        using (var again = await ReportAsync(booklet.Id))
            Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.True((await BookletAsync(booklet.Id)).BranchUpdatePending);
        Assert.Equal(2, (await NotificationsAsync(ana, "BRANCH_UPDATE_REQUESTED")).Length);

        Authenticate(beto);
        using (var response = await WithdrawAsync(booklet.Id))
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await SubmittedAsync(booklet.Id);
    }

    [Fact]
    public async Task OnlyTheCurrentAdvisorWithdrawsTheNotice()
    {
        var (booklet, _) = await RejectedBookletAsync();
        await AssertForbiddenAsync(ana);
        await AssertForbiddenAsync(Carla);
        using (var unknown = await WithdrawAsync(999))
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "urn:dsc:booklet:not-found");

        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        await AssertForbiddenAsync(beto);
        await ActAsync(Carla, (await RequestAsync(booklet.Id, Carla)).Id, "accept");
        await AssertForbiddenAsync(beto);
        Assert.True((await BookletAsync(booklet.Id)).BranchUpdatePending);

        Authenticate(Carla);
        using var withdrawn = await WithdrawAsync(booklet.Id);
        Assert.Equal(HttpStatusCode.NoContent, withdrawn.StatusCode);
        Assert.False((await BookletAsync(booklet.Id)).BranchUpdatePending);

        async Task AssertForbiddenAsync(long personId)
        {
            Authenticate(personId);
            using var response = await WithdrawAsync(booklet.Id);
            await AssertProblemAsync(
                response,
                HttpStatusCode.Forbidden,
                "urn:dsc:authorization:forbidden"
            );
        }
    }

    /// <summary>Cuadernillo de Ana, de Lobatos, con esa rama rechazada por Beto. Queda autenticada Ana.</summary>
    private async Task<(BookletItem Booklet, RecordItem Record)> RejectedBookletAsync()
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);
        using (var response = await ReportAsync(booklet.Id))
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True((await BookletAsync(booklet.Id)).BranchUpdatePending);
        return (booklet, Assert.Single((await HistoryAsync()).Records));
    }

    private async Task<HistoryItem> HistoryAsync()
    {
        Authenticate(ana);
        return (await client.GetFromJsonAsync<HistoryItem>(HistoryPath))!;
    }

    private async Task CorrectAsync(long recordId, object payload)
    {
        using var response = await client.PutAsJsonAsync($"{HistoryPath}/{recordId}", payload);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task CloseAsync(long recordId)
    {
        using var response = await client.PostAsJsonAsync(
            $"{HistoryPath}/{recordId}/close",
            new { endDate = "2027-03-01" }
        );
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private Task<HttpResponseMessage> ReportAsync(long bookletId) =>
        client.PostAsJsonAsync(
            $"{Booklets}/{bookletId}/incorrect-branch",
            new { branchCode = "CUBS" }
        );

    private Task<HttpResponseMessage> WithdrawAsync(long bookletId) =>
        client.DeleteAsync($"{Booklets}/{bookletId}/incorrect-branch");
}
