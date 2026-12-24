using System.Net;
using System.Net.Http.Json;
using DSC.Application.Authorization;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 5")]
public class ManualReviewerHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    private sealed record Candidate(
        long PersonId,
        string FullName,
        string? ScoutGroup,
        int ActiveReviews,
        bool SameScoutGroup,
        bool LedBranch
    );

    private sealed record ChangeItem(string Status, PersonItem? ChangedBy, string? Reason);

    private sealed record HistoryItem(PersonItem Reviewer, string Status, ChangeItem[] Changes);

    private sealed record DetailItem(HistoryItem[] ReviewAssignments);

    [Fact]
    public async Task Allows_previous_rejecter_when_automatic_assignment_found_no_replacement()
    {
        await MemberAsync(Hugo, sameGroup: true);
        var booklet = await SubmittedBookletAsync();
        await AnswerAsync(Hugo, "reject");
        Assert.Null(await ReviewerOfAsync(booklet.Id));
        var candidate = Assert.Single(
            await GetAsync<Candidate[]>($"{Booklets}/{booklet.Id}/reviewer-candidates")
        );
        Assert.Equal(Hugo, candidate.PersonId);
        Assert.True(candidate.SameScoutGroup && candidate.LedBranch);
        Assert.NotNull(candidate.ScoutGroup);
        using var response = await Assign(booklet.Id, Hugo, null);
        Assert.Equal(
            Hugo,
            (await ReadAsync<BookletItem>(response, HttpStatusCode.OK)).Reviewer?.PersonId
        );
        Assert.Equal(2, (await NotificationsAsync(Hugo, "REVIEW_ASSIGNED")).Length);
    }

    private Task<HttpResponseMessage> Assign(
        long id,
        long reviewerPersonId,
        long? expectedAssignmentId,
        string reason = "Cambio de disponibilidad"
    ) =>
        client.PostAsJsonAsync(
            $"{Booklets}/{id}/reviewer",
            new
            {
                reviewerPersonId,
                expectedAssignmentId,
                reason,
            }
        );

    [Fact]
    public async Task Both_operations_and_candidates_forbid_every_other_role()
    {
        var booklet = await SubmittedBookletAsync();
        await MemberAsync(Hugo);
        foreach (var role in SystemRoles.All.Where(r => r.Code != TrainingManager))
        {
            Authenticate(Eva, role.Code);
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (await client.GetAsync($"{Booklets}/{booklet.Id}/reviewer-candidates")).StatusCode
            );
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (await Assign(booklet.Id, Hugo, null)).StatusCode
            );
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (
                    await client.PostAsJsonAsync(
                        $"{Booklets}/{booklet.Id}/not-approved",
                        new { reason = "Cierre" }
                    )
                ).StatusCode
            );
        }
    }

    [Fact]
    public async Task A_manager_without_person_is_forbidden_before_looking_for_the_booklet()
    {
        const string forbidden = "urn:dsc:authorization:forbidden";
        Authenticate(null, TrainingManager);

        using var assign = await Assign(99999, Hugo, null);
        using var close = await client.PostAsJsonAsync(
            $"{Booklets}/99999/not-approved",
            new { reason = "Cierre" }
        );

        await AssertProblemAsync(assign, HttpStatusCode.Forbidden, forbidden);
        await AssertProblemAsync(close, HttpStatusCode.Forbidden, forbidden);
    }

    [Fact]
    public async Task Rejects_current_reviewer_leader_advisor_previous_submitter_and_nonmembers()
    {
        var (booklet, _) = await UnderReviewByHugoAsync();
        var assignment = Assert.Single(await AssignmentsAsync(Hugo));
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        var request = await RequestAsync(booklet.Id, Carla);
        await ActAsync(Carla, request.Id, "accept");
        foreach (var person in new[] { ana, beto, Carla })
            await JoinCommissionAsync(person);
        await JoinCommissionAsync(Iris, "PENDING");
        Authenticate(Eva, TrainingManager);
        Assert.Empty(await GetAsync<Candidate[]>($"{Booklets}/{booklet.Id}/reviewer-candidates"));
        foreach (var person in new[] { Hugo, ana, Carla, beto, Juan, Iris })
            await AssertProblemAsync(
                await Assign(booklet.Id, person, assignment.Id),
                HttpStatusCode.BadRequest,
                "urn:dsc:review-assignment:reviewer-not-eligible"
            );
        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
    }

    [Fact]
    public async Task Requires_current_id_and_reason_and_rejects_stale_view()
    {
        var booklet = await SubmittedBookletAsync();
        await MemberAsync(Iris);
        await MemberAsync(Hugo);
        Authenticate(Eva, TrainingManager);
        var path = $"{Booklets}/{booklet.Id}/reviewer";
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (
                await client.PostAsJsonAsync(
                    path,
                    new { reviewerPersonId = Hugo, reason = "Cambio" }
                )
            ).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (
                await client.PostAsJsonAsync(
                    path,
                    new { reviewerPersonId = Hugo, expectedAssignmentId = (long?)null }
                )
            ).StatusCode
        );
        foreach (var reason in new[] { "", "  ", new string('a', 256) })
            Assert.Equal(
                HttpStatusCode.BadRequest,
                (await Assign(booklet.Id, Hugo, null, reason)).StatusCode
            );
        Assert.Equal(
            HttpStatusCode.OK,
            (await Assign(booklet.Id, Hugo, null, $" {new string('a', 255)} ")).StatusCode
        );
        await AssertProblemAsync(
            await Assign(booklet.Id, Iris, null),
            HttpStatusCode.Conflict,
            "urn:dsc:review-assignment:changed"
        );
        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
    }

    [Fact]
    public async Task Requires_first_submission_and_disallows_approved_third()
    {
        var booklet = await AdvisedBookletAsync();
        await MemberAsync(Iris);
        Authenticate(Eva, TrainingManager);
        await AssertProblemAsync(
            await Assign(booklet.Id, Iris, null),
            HttpStatusCode.Conflict,
            "urn:dsc:review-assignment:not-reassignable"
        );
        await SubmittedAsync(booklet.Id);
        var current = Assert.Single(await AssignmentsAsync(Iris));
        await SetBookletStatusAsync(booklet.Id, "THIRD_SUBMISSION_APPROVED");
        Authenticate(Eva, TrainingManager);
        await AssertProblemAsync(
            await Assign(booklet.Id, Hugo, current.Id),
            HttpStatusCode.Conflict,
            "urn:dsc:review-assignment:not-reassignable"
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reassignment_serializes_with_review_and_revokes_access(bool reviewFirst)
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        var current = Assert.Single(await AssignmentsAsync(Hugo));
        await MemberAsync(Iris);
        Func<Task<HttpResponseMessage>> review = () =>
        {
            Authenticate(Hugo);
            return ReviewAsync(first.Id, "OBSERVED", (ExcelOf(first), "Ajustar ciclo"));
        };
        Func<Task<HttpResponseMessage>> assign = () =>
        {
            Authenticate(Eva, TrainingManager);
            return Assign(booklet.Id, Iris, current.Id);
        };
        var responses = await CompeteForBookletAsync(
            booklet.Id,
            reviewFirst ? [review, assign] : [assign, review]
        );
        Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
        Assert.Equal(
            reviewFirst ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
            responses[1].StatusCode
        );
        Assert.Equal("PENDING", Assert.Single(await AssignmentsAsync(Iris)).Status);
        Assert.Equal(
            "/formacion/revisiones",
            Assert.Single(await NotificationsAsync(Hugo, "REVIEWER_REPLACED")).Link
        );
        Assert.Single(await NotificationsAsync(Iris, "REVIEW_ASSIGNED"));
        Authenticate(Hugo);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.GetAsync($"{Booklets}/{booklet.Id}/submissions")).StatusCode
        );
    }

    [Fact]
    public async Task Removed_member_never_remains_assigned_when_removal_races_assignment()
    {
        var booklet = await SubmittedBookletAsync();
        var membership = await MemberAsync(Iris);
        var results = await CompeteForCommissionAsync(
            () =>
            {
                Authenticate(Eva, TrainingManager);
                return Assign(booklet.Id, Iris, null);
            },
            () => RemoveAsync(membership)
        );
        Assert.Contains(
            results[0].StatusCode,
            new[] { HttpStatusCode.OK, HttpStatusCode.BadRequest }
        );
        Assert.Equal(HttpStatusCode.OK, results[1].StatusCode);
        Assert.Null(await ReviewerOfAsync(booklet.Id));
    }

    [Fact]
    public async Task Two_managers_with_the_same_view_replace_the_reviewer_only_once()
    {
        const long otherManager = 961;
        await RoleHolderAsync(otherManager, TrainingManager);
        var (booklet, _) = await UnderReviewByHugoAsync();
        var current = Assert.Single(await AssignmentsAsync(Hugo));
        await MemberAsync(Iris);
        await MemberAsync(Juan);

        var responses = await CompeteForBookletAsync(
            booklet.Id,
            () =>
            {
                Authenticate(Eva, TrainingManager);
                return Assign(booklet.Id, Iris, current.Id, "Motivo de Eva");
            },
            () =>
            {
                Authenticate(otherManager, TrainingManager);
                return Assign(booklet.Id, Juan, current.Id, "Motivo del otro");
            }
        );

        Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
        await AssertProblemAsync(
            responses[1],
            HttpStatusCode.Conflict,
            "urn:dsc:review-assignment:changed"
        );
        var history = await HistoryAsync(booklet.Id);
        Assert.Equal(
            [(Hugo, "REPLACED"), (Iris, "PENDING")],
            history.Select(x => (x.Reviewer.PersonId, x.Status))
        );
        Assert.Equal(
            [("PENDING", null), ("ACCEPTED", Hugo), ("REPLACED", Eva)],
            history[0].Changes.Select(x => (x.Status, x.ChangedBy?.PersonId))
        );
        var assigned = Assert.Single(history[1].Changes);
        Assert.Equal((Eva, "Motivo de Eva"), (assigned.ChangedBy!.PersonId, assigned.Reason));
        Assert.Single(await NotificationsAsync(Hugo, "REVIEWER_REPLACED"));
        Assert.Empty(await NotificationsAsync(Juan));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rejection_and_reassignment_leave_a_single_reviewer(bool rejectFirst)
    {
        await MemberAsync(Hugo);
        var booklet = await SubmittedBookletAsync();
        var current = Assert.Single(await AssignmentsAsync(Hugo));
        await MemberAsync(Iris);
        await MemberAsync(Juan, "SCOUTS", sameGroup: true);
        Func<Task<HttpResponseMessage>> reject = () =>
        {
            Authenticate(Hugo);
            return client.PostAsync($"{Assignments}/{current.Id}/reject", null);
        };
        Func<Task<HttpResponseMessage>> assign = () =>
        {
            Authenticate(Eva, TrainingManager);
            return Assign(booklet.Id, Juan, current.Id);
        };

        var responses = await CompeteForBookletAsync(
            booklet.Id,
            rejectFirst ? [reject, assign] : [assign, reject]
        );

        Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
        await AssertProblemAsync(
            responses[1],
            HttpStatusCode.Conflict,
            rejectFirst
                ? "urn:dsc:review-assignment:changed"
                : "urn:dsc:review-assignment:already-answered"
        );
        Assert.Equal(
            rejectFirst
                ? [(Hugo, "REJECTED"), (Iris, "PENDING")]
                : [(Hugo, "REPLACED"), (Juan, "PENDING")],
            (await HistoryAsync(booklet.Id)).Select(x => (x.Reviewer.PersonId, x.Status))
        );
    }

    [Fact]
    public async Task Manual_choice_does_not_lift_the_exclusion_of_who_rejected()
    {
        await MemberAsync(Hugo);
        var booklet = await SubmittedBookletAsync();
        await AnswerAsync(Hugo, "reject");
        Authenticate(Eva, TrainingManager);
        Assert.Equal(HttpStatusCode.OK, (await Assign(booklet.Id, Hugo, null)).StatusCode);
        var manual = Assert.Single(await AssignmentsAsync(Hugo), a => a.Status == "PENDING");
        var iris = await MemberAsync(Iris, "SCOUTS", sameGroup: true);
        Authenticate(Eva, TrainingManager);
        Assert.Equal(HttpStatusCode.OK, (await Assign(booklet.Id, Iris, manual.Id)).StatusCode);

        // Hugo cumple todas las preferencias y su última asignación no fue rechazada.
        Assert.Equal(HttpStatusCode.OK, (await RemoveAsync(iris)).StatusCode);

        Assert.Null(await ReviewerOfAsync(booklet.Id));
    }

    private async Task<HistoryItem[]> HistoryAsync(long bookletId)
    {
        Authenticate(Eva, TrainingManager);
        return (await GetAsync<DetailItem>($"{Booklets}/{bookletId}/detail")).ReviewAssignments;
    }
}
