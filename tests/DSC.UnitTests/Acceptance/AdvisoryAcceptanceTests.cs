using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 2")]
public class AdvisoryAcceptanceTests(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: Aceptación")]
    public async Task Scenario1_AcceptanceActivatesAdvisoryNotifiesAndListsLeader()
    {
        var booklet = await StartAsync(beto);
        await ActAsync(beto, booklet.Advisory!.Id, "accept");

        var active = Assert.Single(await GetAsync<AdvisoryItem[]>(MyAdvisories));
        Assert.Equal(
            (ana, booklet.Id, "ACCEPTED"),
            (active.Leader.PersonId, active.BookletId, active.Status)
        );
        Assert.Equal("IN_PROGRESS", (await BookletAsync(booklet.Id)).Status);
        Assert.Single(await NotificationsAsync(ana, "ADVISORY_ACCEPTED"));
    }

    [Fact(DisplayName = "Escenario 2: Rechazo")]
    public async Task Scenario2_RejectionNotifiesAndAllowsAnotherRequest()
    {
        var booklet = await StartAsync(beto);
        await ActAsync(beto, booklet.Advisory!.Id, "reject");

        Assert.Equal("REJECTED", (await BookletAsync(booklet.Id)).Advisory!.Status);
        Assert.Single(await NotificationsAsync(ana, "ADVISORY_REJECTED"));
        var next = await RequestAsync(booklet.Id, Carla);
        Assert.Equal((Carla, "REQUESTED"), (next.Advisor.PersonId, next.Status));
    }

    [Fact(DisplayName = "Escenario 3: Fin del vínculo por el dirigente")]
    public async Task Scenario3_LeaderTerminationBlocksSubmissionUntilNewAcceptance()
    {
        var booklet = await AdvisedBookletAsync();
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");

        Assert.Single(await NotificationsAsync(beto, "ADVISORY_TERMINATED"));
        Authenticate(beto);
        using (var former = await SubmitAsync(booklet.Id))
            Assert.Equal(HttpStatusCode.Forbidden, former.StatusCode);
        var next = await RequestAsync(booklet.Id, Carla);
        Authenticate(Carla);
        using (var pending = await SubmitAsync(booklet.Id))
            Assert.Equal(HttpStatusCode.Forbidden, pending.StatusCode);
        await ActAsync(Carla, next.Id, "accept");
        using var sent = await SubmitAsync(booklet.Id);
        Assert.Equal(
            Carla,
            (await ReadAsync<SubmissionItem>(sent, HttpStatusCode.Created)).SubmittedBy.PersonId
        );
    }

    [Fact(DisplayName = "Escenario 4: Fin del vínculo por el asesor")]
    public async Task Scenario4_AdvisorTerminationNotifiesLeaderToChooseAgain()
    {
        var booklet = await AdvisedBookletAsync();
        await ActAsync(beto, booklet.Advisory!.Id, "terminate");

        Assert.Single(await NotificationsAsync(ana, "ADVISORY_TERMINATED"));
        var waiting = await BookletAsync(booklet.Id);
        Assert.Equal("AWAITING_ADVISOR", waiting.Status);
        Assert.Equal("TERMINATED", waiting.Advisory!.Status);
        Assert.Null(waiting.NextSubmission);
        Assert.Equal("REQUESTED", (await RequestAsync(booklet.Id, Carla)).Status);
    }

    [Fact(DisplayName = "Escenario 5: Nuevo asesor que era revisor")]
    public async Task Scenario5_NewAdvisorIsReplacedByHighestPriorityReviewerOnAcceptance()
    {
        await EnrollAsync(Carla);
        var booklet = await AdvisedBookletAsync();
        var submission = await SubmittedAsync(booklet.Id);
        await AnswerAsync(Carla, "accept");
        await EnrollAsync(Hugo, "SCOUTS");
        await EnrollAsync(Iris);
        // Con más carga que Hugo, Iris solo gana si la rama pesa más.
        await AssertAssignedAsync(Iris, await SubmitForLeaderAsync(2100, "CUBS"));
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        var next = await RequestAsync(booklet.Id, Carla);
        Assert.Equal(Carla, await ReviewerOfAsync(booklet.Id));

        await ActAsync(Carla, next.Id, "accept");

        await AssertAssignedAsync(Iris, submission);
        Assert.Equal("REPLACED", Assert.Single(await AssignmentsAsync(Carla)).Status);
    }

    [Fact(DisplayName = "Escenario 6: Historial de vínculos")]
    public async Task Scenario6_ManagerSeesBothChangesWithDatesAndActors()
    {
        var start = now.UtcDateTime;
        var booklet = await AdvisedBookletAsync();
        now = now.AddDays(1);
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        now = now.AddDays(1);
        var second = await RequestAsync(booklet.Id, Carla);
        await ActAsync(Carla, second.Id, "accept");
        now = now.AddDays(1);
        await ActAsync(Carla, second.Id, "terminate");
        now = now.AddDays(1);
        var third = await RequestAsync(booklet.Id, beto);
        await ActAsync(beto, third.Id, "accept");

        Authenticate(Eva, TrainingManager);
        var history = await GetAsync<AdvisoryItem[]>($"{Advisories}?bookletId={booklet.Id}");
        Assert.Equal(3, history.Length);
        var first = Assert.Single(history, a => a.Id == booklet.Advisory.Id);
        var middle = Assert.Single(history, a => a.Id == second.Id);
        var current = Assert.Single(history, a => a.Id == third.Id);
        Assert.Equal(
            (beto, start, "TERMINATED"),
            (first.Advisor.PersonId, first.RequestedAt, first.Status)
        );
        Assert.Equal(
            (Carla, start.AddDays(2), "TERMINATED"),
            (middle.Advisor.PersonId, middle.RequestedAt, middle.Status)
        );
        Assert.Equal(
            (beto, start.AddDays(4), "ACCEPTED"),
            (current.Advisor.PersonId, current.RequestedAt, current.Status)
        );
        Assert.Equal((ana, start.AddDays(1)), Termination(first));
        Assert.Equal((Carla, start.AddDays(3)), Termination(middle));

        static (long, DateTime) Termination(AdvisoryItem item)
        {
            var change = Assert.Single(item.Changes, c => c.Status == "TERMINATED");
            return (change.ChangedBy.PersonId, change.ChangedAt);
        }
    }
}
