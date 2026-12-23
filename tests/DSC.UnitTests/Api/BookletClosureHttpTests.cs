using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 6")]
public class BookletClosureHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    private sealed record Closure(
        string Status,
        string Reason,
        PersonItem ClosedBy,
        DateTime ClosedAt
    );

    private sealed record ClosedBooklet(Closure Closure);

    private sealed record AdvisoryState(string BookletStatus);

    private sealed record Load(long PersonId, int ActiveReviews);

    private Task<HttpResponseMessage> Close(long id, string reason = "Plazo agotado") =>
        client.PostAsJsonAsync($"{Booklets}/{id}/not-approved", new { reason });

    [Fact]
    public async Task Closing_records_decision_releases_reviewer_notifies_both_and_allows_restart()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        Authenticate(Eva, TrainingManager);
        using var response = await Close(booklet.Id);
        var closed = await ReadAsync<ClosedBooklet>(response, HttpStatusCode.OK);
        Assert.Equal("NOT_APPROVED", closed.Closure.Status);
        Assert.Equal("Plazo agotado", closed.Closure.Reason);
        Assert.Equal(Eva, closed.Closure.ClosedBy.PersonId);
        Assert.NotEqual(default, closed.Closure.ClosedAt);
        Assert.Equal(closed, await GetAsync<ClosedBooklet>($"{Booklets}/{booklet.Id}"));
        Assert.Equal(HttpStatusCode.Conflict, (await Close(booklet.Id)).StatusCode);
        Assert.Null(await ReviewerOfAsync(booklet.Id));
        Assert.Equal(
            "/formacion/cuadernillo",
            Assert.Single(await NotificationsAsync(ana, "BOOKLET_NOT_APPROVED")).Link
        );
        Assert.Equal(
            "/formacion/asesorias",
            Assert.Single(await NotificationsAsync(beto, "BOOKLET_NOT_APPROVED")).Link
        );
        Authenticate(Hugo);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await ReviewAsync(first.Id, "APPROVED")).StatusCode
        );
        Assert.Equal(booklet.LevelCode, (await StartAsync(beto)).LevelCode);
    }

    [Fact]
    public async Task Rejects_invalid_reason_and_blocks_advisory_answer_after_closing()
    {
        var booklet = await StartAsync(beto);
        Authenticate(Eva, TrainingManager);
        foreach (var reason in new[] { "", "  ", new string('x', 501) })
            Assert.Equal(HttpStatusCode.BadRequest, (await Close(booklet.Id, reason)).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (
                await client.PostAsJsonAsync($"{Booklets}/{booklet.Id}/not-approved", new { })
            ).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.OK,
            (await Close(booklet.Id, $" {new string('x', 500)} ")).StatusCode
        );
        Assert.Empty(await NotificationsAsync(beto, "BOOKLET_NOT_APPROVED"));
        Assert.Equal(
            "NOT_APPROVED",
            Assert.Single(await GetAsync<AdvisoryState[]>(MyAdvisories)).BookletStatus
        );
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await PostAsync(booklet.Advisory!.Id, "accept")).StatusCode
        );
    }

    [Fact]
    public async Task Closing_before_concurrent_submission_prevents_submission()
    {
        var booklet = await AdvisedBookletAsync();
        var responses = await CompeteForBookletAsync(
            booklet.Id,
            () =>
            {
                Authenticate(Eva, TrainingManager);
                return Close(booklet.Id);
            },
            () =>
            {
                Authenticate(beto);
                return SubmitAsync(booklet.Id);
            }
        );
        Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, responses[1].StatusCode);
        Authenticate(beto);
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitAsync(booklet.Id)).StatusCode);
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task Closing_pending_assignment_reduces_load_and_blocks_acceptance()
    {
        await MemberAsync(Hugo);
        var booklet = await SubmittedBookletAsync();
        var assignment = Assert.Single(await AssignmentsAsync(Hugo));
        var other = Assert.Single(await LoadAsync(Iris, 1));
        Authenticate(Eva, TrainingManager);
        var path = $"{Booklets}/{other}/reviewer-candidates";
        Assert.Equal(1, Assert.Single(await GetAsync<Load[]>(path)).ActiveReviews);
        Assert.Equal(HttpStatusCode.OK, (await Close(booklet.Id)).StatusCode);
        Assert.Equal(0, Assert.Single(await GetAsync<Load[]>(path)).ActiveReviews);
        Authenticate(Hugo);
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await client.PostAsync($"{Assignments}/{assignment.Id}/accept", null)).StatusCode
        );
    }

    [Fact]
    public async Task Can_restart_failed_first_level_while_third_level_active()
    {
        var booklet = await SubmittedBookletAsync();
        await SetBookletStatusAsync(booklet.Id, "THIRD_SUBMISSION_APPROVED");
        Assert.Equal("IM III", (await StartAsync(Carla)).LevelCode);
        Authenticate(Eva, TrainingManager);
        Assert.Equal(HttpStatusCode.OK, (await Close(booklet.Id)).StatusCode);
        Assert.Equal("IM I-II", (await StartAsync(beto)).LevelCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Without_current_advisor_prefers_last_submitter_then_last_accepted(
        bool submitted
    )
    {
        var booklet = await AdvisedBookletAsync();
        if (submitted)
            await SubmittedAsync(booklet.Id);
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        var request = await RequestAsync(booklet.Id, Carla);
        await ActAsync(Carla, request.Id, "accept");
        await ActAsync(Carla, request.Id, "terminate");
        Authenticate(Eva, TrainingManager);
        Assert.Equal(HttpStatusCode.OK, (await Close(booklet.Id)).StatusCode);
        Assert.Single(await NotificationsAsync(submitted ? beto : Carla, "BOOKLET_NOT_APPROVED"));
        Assert.Empty(await NotificationsAsync(submitted ? Carla : beto, "BOOKLET_NOT_APPROVED"));
    }
}
