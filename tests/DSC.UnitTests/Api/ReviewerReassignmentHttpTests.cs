using System.Net;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>Reasignación del revisor al cambiar de asesor (#266) y al dar de baja a un miembro (#275).</summary>
[Collection("Training requirements PostgreSQL 6")]
public class ReviewerReassignmentHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReviewerWhoBecomesTheAdvisorIsReplaced(bool hadAccepted)
    {
        await MemberAsync(Carla);
        await MemberAsync(Hugo, "SCOUTS");
        var booklet = await SubmittedBookletAsync();
        Assert.Equal(Carla, booklet.Reviewer!.PersonId);
        if (hadAccepted)
            await AnswerAsync(Carla, "accept");
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        var advisory = await RequestAsync(booklet.Id, Carla);
        Assert.Equal(Carla, await ReviewerOfAsync(booklet.Id));

        await ActAsync(Carla, advisory.Id, "accept");

        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
        var replaced = Assert.Single(await AssignmentsAsync(Carla));
        Assert.Equal(("REPLACED", null), (replaced.Status, replaced.PendingSubmissionId));
        Assert.Equal("PENDING", Assert.Single(await AssignmentsAsync(Hugo)).Status);
        Assert.Single(await NotificationsAsync(Hugo, "REVIEW_ASSIGNED"));
        // Beto y Carla aceptaron la asesoría.
        Assert.Equal(2, (await NotificationsAsync(ana, "ADVISORY_ACCEPTED")).Length);
        string[] expected = hadAccepted
            ? ["PENDING:", $"ACCEPTED:{Carla}", $"REPLACED:{Carla}"]
            : ["PENDING:", $"REPLACED:{Carla}"];
        Assert.Equal(expected, await HistoryAsync(replaced.Id));

        Authenticate(Carla);
        using var answer = await client.PostAsync($"{Assignments}/{replaced.Id}/accept", null);
        await AssertProblemAsync(
            answer,
            HttpStatusCode.Conflict,
            "urn:dsc:review-assignment:already-answered"
        );
    }

    [Fact]
    public async Task AnotherAdvisorKeepsTheReviewer()
    {
        await MemberAsync(Hugo);
        await MemberAsync(Iris);
        await LoadAsync(Iris, 1);
        var booklet = await SubmittedBookletAsync();
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");

        await ActAsync(Carla, (await RequestAsync(booklet.Id, Carla)).Id, "accept");

        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
        Assert.Single(await NotificationsAsync(Hugo, "REVIEW_ASSIGNED"));
    }

    [Theory]
    [InlineData("reject")]
    [InlineData("remove")]
    public async Task AFormerAdvisorNeverReviewsTheSubmissionTheyMade(string cause)
    {
        var membershipId = await MemberAsync(Hugo);
        var booklet = await SubmittedBookletAsync();
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        // Beto cumple todas las preferencias; Iris, ninguna.
        await MemberAsync(beto);
        await MemberAsync(Iris, "SCOUTS", sameGroup: true);

        if (cause == "reject")
            await AnswerAsync(Hugo, "reject");
        else
            await RemovedAsync(membershipId);

        Assert.Equal(Iris, await ReviewerOfAsync(booklet.Id));
        Assert.Empty(await AssignmentsAsync(beto));
    }

    [Fact]
    public async Task RemovingAMemberReassignsEveryReviewInProgress()
    {
        var membershipId = await MemberAsync(Hugo);
        await MemberAsync(Iris);
        await MemberAsync(Juan);
        var accepted = Assert.Single(await LoadAsync(Hugo, 1));
        var pending = Assert.Single(await LoadAsync(Hugo, 1, assignmentStatus: "PENDING"));
        var closed = Assert.Single(await LoadAsync(Hugo, 1, bookletStatus: "LEVEL_CONFIRMED"));

        using var response = await RemoveAsync(membershipId, " Cambio de distrito ");

        var removed = await ReadAsync<MembershipItem>(response, HttpStatusCode.OK);
        Assert.Equal((Hugo, "REMOVED"), (removed.Person.PersonId, removed.Status));
        var change = Assert.Single(removed.Changes);
        Assert.Equal(("REMOVED", "Cambio de distrito"), (change.Status, change.Reason));
        Assert.Equal(Eva, change.ChangedBy?.PersonId);
        Assert.Equal(now.UtcDateTime, change.ChangedAt);
        // Con la misma prioridad, la segunda reasignación ya cuenta la primera.
        Assert.Equal(
            [Iris, Juan],
            new[]
            {
                (await ReviewerOfAsync(accepted))!.Value,
                (await ReviewerOfAsync(pending))!.Value,
            }.Order()
        );
        Assert.Equal(Hugo, await ReviewerOfAsync(closed));
        // La registra quien da la baja, no el miembro retirado.
        var replaced = (await AssignmentsAsync(Hugo)).Single(x => x.Booklet.Id == accepted);
        Assert.Equal($"REPLACED:{Eva}", (await HistoryAsync(replaced.Id)).Last());
        Assert.Single(await NotificationsAsync(Iris, "REVIEW_ASSIGNED"));
        Assert.Single(await NotificationsAsync(Juan, "REVIEW_ASSIGNED"));
        Authenticate(Hugo);
        using var lost = await client.GetAsync($"{Booklets}/{accepted}");
        Assert.Equal(HttpStatusCode.Forbidden, lost.StatusCode);
    }

    [Fact]
    public async Task ReassigningTheSamePersonAgainNotifiesAgain()
    {
        var hugo = await MemberAsync(Hugo);
        var booklet = Assert.Single(await LoadAsync(Hugo, 1));
        var iris = await MemberAsync(Iris);
        await RemovedAsync(hugo);
        hugo = await JoinCommissionAsync(Hugo);
        await RemovedAsync(iris);
        await JoinCommissionAsync(Iris);

        await RemovedAsync(hugo);

        Assert.Equal(Iris, await ReviewerOfAsync(booklet));
        Assert.Equal(2, (await NotificationsAsync(Iris, "REVIEW_ASSIGNED")).Length);
    }

    [Fact]
    public async Task RemovalIsOnlyForTheTrainingManagerAndForCurrentMembers()
    {
        var membershipId = await MemberAsync(Hugo);
        var invitationId = await MemberAsync(Iris, status: "PENDING");
        foreach (var role in new[] { "SCOUT_LEADER", AdultsCoordinator, "ADMIN" })
        {
            Authenticate(Eva, role);
            using var forbidden = await client.PostAsync($"{Members}/{membershipId}/remove", null);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        using (var missing = await RemoveAsync(9999))
            await AssertProblemAsync(
                missing,
                HttpStatusCode.NotFound,
                "urn:dsc:review-commission:member-not-found"
            );
        using (var invited = await RemoveAsync(invitationId))
            await AssertProblemAsync(
                invited,
                HttpStatusCode.Conflict,
                "urn:dsc:review-commission:not-a-member"
            );
        using (var tooLong = await RemoveAsync(membershipId, new string('a', 256)))
            await AssertProblemAsync(tooLong, HttpStatusCode.BadRequest, null);

        Authenticate(Eva, TrainingManager);
        using (var withoutBody = await client.PostAsync($"{Members}/{membershipId}/remove", null))
            Assert.Equal(HttpStatusCode.OK, withoutBody.StatusCode);
        using var again = await RemoveAsync(membershipId);
        await AssertProblemAsync(
            again,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:not-a-member"
        );
    }

    [Fact]
    public async Task ARemovalAndAFirstSubmissionNeverLeaveTheRemovedMemberAsReviewer()
    {
        var membershipId = await MemberAsync(Hugo);
        await MemberAsync(Iris, "SCOUTS");
        var other = Assert.Single(await LoadAsync(Hugo, 1));
        var booklet = await AdvisedBookletAsync();

        var responses = await CompeteForCommissionAsync(
            () => RemoveAsync(membershipId),
            () =>
            {
                Authenticate(beto);
                return SubmitAsync(booklet.Id);
            }
        );

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Created],
            responses.Select(r => r.StatusCode)
        );
        Assert.Equal(Iris, await ReviewerOfAsync(booklet.Id));
        Assert.Equal(Iris, await ReviewerOfAsync(other));
    }

    [Fact]
    public async Task ARemovalAndTheReviewerBecomingAdvisorOfTheSameBookletBothSucceed()
    {
        var membershipId = await MemberAsync(Carla);
        await MemberAsync(Hugo, "SCOUTS");
        var booklet = await SubmittedBookletAsync();
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        var advisory = await RequestAsync(booklet.Id, Carla);

        var responses = await CompeteForCommissionAsync(
            () => RemoveAsync(membershipId),
            () =>
            {
                Authenticate(Carla);
                return PostAsync(advisory.Id, "accept");
            }
        );

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
        Assert.Single(await AssignmentsAsync(Hugo));
    }

    private async Task RemovedAsync(long membershipId)
    {
        using var response = await RemoveAsync(membershipId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>Historial "estado:persona" de una asignación; sin persona si lo hizo el sistema.</summary>
    private Task<List<string>> HistoryAsync(long assignmentId) =>
        db
            .Database.SqlQuery<string>(
                $"""
                SELECT status || ':' || COALESCE(changed_by_person_id::text, '') AS "Value"
                FROM review_assignment_change WHERE assignment_id = {assignmentId} ORDER BY id
                """
            )
            .ToListAsync();
}
