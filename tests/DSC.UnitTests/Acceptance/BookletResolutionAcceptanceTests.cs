using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>Historia 6.4 (#176).</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 3")]
public class BookletResolutionAcceptanceTests(RequirementsPostgres postgres)
    : ApprovalAcceptanceHost(postgres)
{
    private const string Reason = "No hay otro revisor de la rama.";
    private const string NotApproved = "BOOKLET_NOT_APPROVED";

    private sealed record AuditItem(string Status, PersonItem? ChangedBy, string? Reason);

    private sealed record AssignedItem(PersonItem Reviewer, string Status, AuditItem[] Changes);

    private sealed record DetailItem(AssignedItem[] ReviewAssignments);

    private sealed record ClosureItem(string Status, string? Reason, PersonItem ClosedBy);

    private sealed record ClosedItem(string Status, PersonItem? Reviewer, ClosureItem? Closure);

    [Fact(DisplayName = "Escenario 1: Reasignación manual")]
    public async Task Scenario1_TheChosenMemberBecomesTheReviewerAndIsNotified()
    {
        var booklet = await SubmittedBookletAsync();
        await EnrollAsync(Hugo);
        Assert.Null(await ReviewerOfAsync(booklet.Id));

        using var response = await AssignAsync(booklet.Id, Hugo);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
        var assignment = Assert.Single(await AssignmentsAsync(Hugo));
        Assert.Equal(
            $"/formacion/revisiones?asignacion={assignment.Id}",
            Assert.Single(await NotificationsAsync(Hugo, "REVIEW_ASSIGNED")).Link
        );
        AsManager();
        var detail = await GetAsync<DetailItem>($"{Booklets}/{booklet.Id}/detail");
        var change = Assert.Single(Assert.Single(detail.ReviewAssignments).Changes);
        Assert.Equal(
            ("PENDING", Eva, Reason),
            (change.Status, change.ChangedBy?.PersonId, change.Reason)
        );
    }

    [Fact(DisplayName = "Escenario 2: Reasignar al asesor")]
    public async Task Scenario2_TheAdvisorCannotBeAssignedAsReviewer()
    {
        await EnrollAsync(beto);
        var booklet = await SubmittedBookletAsync();

        using var response = await AssignAsync(booklet.Id, beto);

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:review-assignment:reviewer-not-eligible"
        );
        Assert.Null(await ReviewerOfAsync(booklet.Id));
        Assert.Empty(await AssignmentsAsync(beto));
        Assert.Empty(await NotificationsAsync(beto, "REVIEW_ASSIGNED"));
    }

    [Fact(DisplayName = "Escenario 3: Cuadernillo no aprobado")]
    public async Task Scenario3_ClosingFreesTheReviewerAndLetsTheLeaderStartAgain()
    {
        var (booklet, _) = await FirstUnderReviewAsync();
        // El año de práctica termina el 30/01/2028.
        now = new(2028, 1, 31, 15, 0, 0, TimeSpan.Zero);
        var overdue = (await BookletAsync(booklet.Id)).KeyDates!.ThirdSubmission;
        Assert.Equal(("2028-01-30", "OVERDUE"), (overdue.Date, overdue.Status));

        using var response = await CloseAsync(booklet.Id, "Pasó el año máximo.");

        var closed = await ReadAsync<ClosedItem>(response, HttpStatusCode.OK);
        Assert.Equal("NOT_APPROVED", closed.Status);
        Assert.Equal(
            ("NOT_APPROVED", "Pasó el año máximo.", Eva),
            (closed.Closure!.Status, closed.Closure.Reason, closed.Closure.ClosedBy.PersonId)
        );
        Assert.Null(closed.Reviewer);
        Assert.Equal("REPLACED", Assert.Single(await AssignmentsAsync(Hugo)).Status);
        Assert.Single(await NotificationsAsync(ana, NotApproved));
        Assert.Single(await NotificationsAsync(beto, NotApproved));
        var restarted = await StartAsync(beto);
        Assert.NotEqual(booklet.Id, restarted.Id);
        Assert.Equal(("IM I-II", "AWAITING_ADVISOR"), (restarted.LevelCode, restarted.Status));
    }

    [Theory(DisplayName = "Escenario 4: Sin motivo")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Scenario4_ClosingWithoutAReasonIsRejected(string? reason)
    {
        var (booklet, _) = await FirstUnderReviewAsync();

        using var response = await CloseAsync(booklet.Id, reason);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, null);
        Assert.Equal("IN_PROGRESS", (await BookletAsync(booklet.Id)).Status);
        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
        Assert.Empty(await NotificationsAsync(ana, NotApproved));
    }

    /// <summary>Eva asigna un revisor a un cuadernillo que no tiene ninguno.</summary>
    private Task<HttpResponseMessage> AssignAsync(long bookletId, long reviewerPersonId)
    {
        AsManager();
        return client.PostAsJsonAsync(
            $"{Booklets}/{bookletId}/reviewer",
            new
            {
                reviewerPersonId,
                reason = Reason,
                expectedAssignmentId = (long?)null,
            }
        );
    }
}
