using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.UnitTests.Api;

/// <summary>Historia 5.3 (#173): asignación automática del revisor y su respuesta.</summary>
[Collection("Training requirements PostgreSQL 4")]
public class ReviewerAssignmentHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    [Fact]
    public async Task Scenario1_AnotherGroupAndTheBranchWeighMoreThanTheLoad()
    {
        await MemberAsync(Hugo, ledBranchInThePast: true);
        await MemberAsync(Iris, "SCOUTS");
        await MemberAsync(Juan, sameGroup: true);
        await LoadAsync(Hugo, 3);

        var booklet = await SubmittedBookletAsync();

        Assert.Equal(new PersonItem(Hugo, "Hugo Ficticia"), booklet.Reviewer);
        var assignment = Assert.Single(
            await AssignmentsAsync(Hugo),
            a => a.Booklet.Id == booklet.Id
        );
        Assert.Equal("PENDING", assignment.Status);
        Assert.Equal(now.UtcDateTime, assignment.AssignedAt);
        Assert.Equal(new PersonItem(ana, "Ana Ficticia"), assignment.Booklet.Leader);
        Assert.Equal(
            ("IM I-II", "CUBS"),
            (assignment.Booklet.LevelCode, assignment.Booklet.Branch.Code)
        );
        Assert.Equal(
            await ScalarAsync(
                $"SELECT id AS \"Value\" FROM submission WHERE booklet_id = {booklet.Id}"
            ),
            assignment.PendingSubmissionId
        );
        var notification = Assert.Single(await NotificationsAsync(Hugo));
        Assert.Equal("REVIEW_ASSIGNED", notification.Type);
        Assert.Contains("Ana Ficticia", notification.Text);
        Assert.Equal($"/formacion/revisiones?asignacion={assignment.Id}", notification.Link);
        Assert.Empty(await NotificationsAsync(Iris));
    }

    [Fact]
    public async Task Scenario2_ARejectionPassesToTheNextCandidateAndNeverComesBack()
    {
        await MemberAsync(Hugo);
        await MemberAsync(Iris, "SCOUTS");
        var booklet = await SubmittedBookletAsync();
        Assert.Equal(Hugo, booklet.Reviewer!.PersonId);

        var rejected = await AnswerAsync(Hugo, "reject");

        Assert.Equal(("REJECTED", null), (rejected.Status, rejected.PendingSubmissionId));
        Assert.Equal(Iris, await ReviewerOfAsync(booklet.Id));
        Assert.Single(await NotificationsAsync(Iris, "REVIEW_ASSIGNED"));
        await AssertCannotReadAsync(Hugo, booklet.Id);

        // Hugo sigue siendo miembro, pero ya no es candidato de este cuadernillo.
        await AnswerAsync(Iris, "reject");
        Assert.Null(await ReviewerOfAsync(booklet.Id));
        Assert.Single(await NotificationsAsync(Hugo, "REVIEW_ASSIGNED"));
        Assert.Equal("REJECTED", Assert.Single(await AssignmentsAsync(Hugo)).Status);
    }

    [Theory]
    [InlineData("PENDING", "ACCEPTED")]
    [InlineData("ACCEPTED", "PENDING")]
    public async Task BothActiveStatesCountTowardsLoad(string two, string one)
    {
        await MemberAsync(Hugo);
        await MemberAsync(Iris);
        await LoadAsync(Hugo, 2, assignmentStatus: two);
        await LoadAsync(Iris, 1, assignmentStatus: one);

        Assert.Equal(Iris, (await SubmittedBookletAsync()).Reviewer!.PersonId);
    }

    [Fact]
    public async Task AnApprovedThirdSubmissionStillCountsTowardsLoad()
    {
        await MemberAsync(Hugo);
        await MemberAsync(Iris);
        await LoadAsync(Hugo, 2, "THIRD_SUBMISSION_APPROVED");
        await LoadAsync(Iris, 1);

        Assert.Equal(Iris, (await SubmittedBookletAsync()).Reviewer!.PersonId);
    }

    [Theory]
    [InlineData("LEVEL_CONFIRMED", "ACCEPTED")]
    [InlineData("NOT_APPROVED", "ACCEPTED")]
    [InlineData("IN_PROGRESS", "REPLACED")]
    [InlineData("IN_PROGRESS", "REJECTED")]
    public async Task InactiveReviewsDoNotCountTowardsLoad(string booklet, string assignment)
    {
        await MemberAsync(Hugo);
        await MemberAsync(Iris);
        await LoadAsync(Hugo, 1);
        await LoadAsync(Iris, 2, booklet, assignment);

        Assert.Equal(Iris, (await SubmittedBookletAsync()).Reviewer!.PersonId);
    }

    [Fact]
    public async Task Scenario4_TheAdvisorTheLeaderAndInviteesAreNeverAssigned()
    {
        foreach (var personId in new[] { ana, beto })
        {
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO scout_leader (person_id, is_speaker_eligible) VALUES ({personId}, false) ON CONFLICT DO NOTHING"
            );
            await JoinCommissionAsync(personId);
        }
        await MemberAsync(Hugo, status: "PENDING");
        await MemberAsync(Juan, "ROVERS", sameGroup: true);
        await LoadAsync(Juan, 2);

        Assert.Equal(Juan, (await SubmittedBookletAsync()).Reviewer!.PersonId);
    }

    [Fact]
    public async Task Scenario5_WithoutCandidatesTheSubmissionStandsAndEveryActiveManagerIsAlerted()
    {
        await AccountAsync(921, "ACTIVE", TrainingManager);
        await AccountAsync(922, "ACTIVE", TrainingManager);
        await AccountAsync(923, "BLOCKED", TrainingManager);
        await AccountAsync(924, "ACTIVE", TrainingManager, validUntil: new DateOnly(2027, 3, 5));
        await AccountAsync(925, "ACTIVE", AdultsCoordinator);
        await AccountAsync(926, "ACTIVE", TrainingManager, validFrom: new DateOnly(2027, 3, 7));
        await AccountAsync(927, "ACTIVE", TrainingManager, validUntil: new DateOnly(2027, 3, 6));

        var booklet = await SubmittedBookletAsync();

        Assert.Null(booklet.Reviewer);
        Assert.Single(booklet.Submissions);
        foreach (var manager in new long[] { 921, 922, 927 })
        {
            var alert = Assert.Single(await NotificationsAsync(manager));
            Assert.Equal("NO_REVIEWER_AVAILABLE", alert.Type);
            Assert.Contains("Ana Ficticia", alert.Text);
            Assert.Equal($"/formacion/cuadernillo/{booklet.Id}/envios", alert.Link);
        }
        foreach (var other in new long[] { 923, 924, 925, 926 })
            Assert.Empty(await NotificationsAsync(other));
    }

    [Fact]
    public async Task RunningOutOfCandidatesAfterARejectionAlsoAlerts()
    {
        await AccountAsync(921, "ACTIVE", TrainingManager);
        await MemberAsync(Hugo);
        await SubmittedBookletAsync();
        Assert.Empty(await NotificationsAsync(921));

        await AnswerAsync(Hugo, "reject");

        Assert.Single(await NotificationsAsync(921, "NO_REVIEWER_AVAILABLE"));
    }

    [Fact]
    public async Task Scenario6_TheSecondSubmissionKeepsTheReviewer()
    {
        await MemberAsync(Hugo);
        var booklet = await SubmittedBookletAsync();
        Assert.Equal("ACCEPTED", (await AnswerAsync(Hugo, "accept")).Status);
        await ObserveSubmissionsAsync(db, beto);
        Assert.Null(Assert.Single(await AssignmentsAsync(Hugo)).PendingSubmissionId);
        await MemberAsync(Iris);

        var second = await SubmittedAsync(booklet.Id, number: 2);

        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
        var assignment = Assert.Single(await AssignmentsAsync(Hugo));
        Assert.Equal(("ACCEPTED", second.Id), (assignment.Status, assignment.PendingSubmissionId));
        Assert.Empty(await AssignmentsAsync(Iris));
    }

    [Fact]
    public async Task OnlyTheAssignedReviewerAnswersAndOnlyOnce()
    {
        await MemberAsync(Hugo);
        await SubmittedBookletAsync();
        var id = Assert.Single(await AssignmentsAsync(Hugo)).Id;

        Authenticate(Iris);
        await AssertAnswerAsync(id, HttpStatusCode.Forbidden, "urn:dsc:authorization:forbidden");
        await AssertAnswerAsync(
            9999,
            HttpStatusCode.NotFound,
            "urn:dsc:review-assignment:not-found"
        );
        await AnswerAsync(Hugo, "accept");
        await AssertAnswerAsync(
            id,
            HttpStatusCode.Conflict,
            "urn:dsc:review-assignment:already-answered"
        );
        Authenticate(null);
        await AssertAnswerAsync(id, HttpStatusCode.Forbidden, "urn:dsc:authorization:forbidden");
        using var list = await client.GetAsync(MyAssignments);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
    }

    [Fact]
    public async Task SimultaneousAnswersHaveASingleWinner()
    {
        await MemberAsync(Hugo);
        await MemberAsync(Iris);
        await LoadAsync(Iris, 1);
        var booklet = await SubmittedBookletAsync();
        var id = Assert.Single(await AssignmentsAsync(Hugo)).Id;

        var answers = await Task.WhenAll(
            Enumerable
                .Range(0, 6)
                .Select(i =>
                    client.PostAsync(
                        $"{Assignments}/{id}/{(i % 2 == 0 ? "accept" : "reject")}",
                        null
                    )
                )
        );

        Assert.Single(answers, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(5, answers.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var status = Assert.Single(await AssignmentsAsync(Hugo)).Status;
        Assert.Equal(status == "ACCEPTED" ? Hugo : Iris, await ReviewerOfAsync(booklet.Id));
    }

    [Fact]
    public async Task TheReviewerReadsTheBookletItsSubmissionsAndItsFiles()
    {
        await MemberAsync(Hugo);
        var booklet = await SubmittedBookletAsync();

        Authenticate(Hugo);
        Assert.Equal(
            Hugo,
            (await GetAsync<BookletItem>($"{Booklets}/{booklet.Id}")).Reviewer!.PersonId
        );
        var submission = Assert.Single(
            await GetAsync<SubmissionItem[]>($"{Booklets}/{booklet.Id}/submissions")
        );
        var filePath = $"/api/v1/files/{submission.Files[0].FileId}";
        using (var file = await client.GetAsync(filePath))
            Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        await AssertCannotReadAsync(Iris, booklet.Id);

        await AnswerAsync(Hugo, "reject");
        using var lost = await client.GetAsync(filePath);
        Assert.Equal(HttpStatusCode.Forbidden, lost.StatusCode);
    }

    [Fact]
    public async Task TheDatabaseAllowsOnlyOneCurrentAssignmentPerBooklet()
    {
        var bookletId = Assert.Single(await LoadAsync(Hugo, 1));

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlAsync(
                $"INSERT INTO review_assignment (booklet_id, reviewer_person_id, status, assigned_at) VALUES ({bookletId}, {Iris}, 'PENDING', now())"
            )
        );

        Assert.Equal("ux_review_assignment_booklet_open", error.ConstraintName);
    }

    [Fact]
    public async Task TwoFirstSubmissionsDoNotBothTakeTheLeastLoadedReviewer()
    {
        await MemberAsync(Hugo);
        await MemberAsync(Iris);
        var first = await AdvisedBookletAsync();
        var second = await OtherAdvisedBookletAsync(Dora);

        Authenticate(beto);
        var responses = await CompeteForCommissionAsync(
            () => SubmitAsync(first.Id),
            () => SubmitAsync(second.Id)
        );

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(
            [Hugo, Iris],
            new[]
            {
                (await ReviewerOfAsync(first.Id))!.Value,
                (await ReviewerOfAsync(second.Id))!.Value,
            }.Order()
        );
    }

    private async Task<BookletItem> OtherAdvisedBookletAsync(long leaderId)
    {
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO scout_affiliation
                (person_id, scout_group_id, branch_id, scout_position_id, valid_from, is_primary)
            SELECT {leaderId}, {groupId}, id, {leaderPositionId}, DATE '2022-01-01', true
            FROM branch WHERE code = 'CUBS'
            """
        );
        Authenticate(leaderId);
        using var response = await client.PostAsJsonAsync(
            MyBooklets,
            new { advisorPersonId = beto }
        );
        var booklet = await ReadAsync<BookletItem>(response, HttpStatusCode.Created);
        await ActAsync(beto, booklet.Advisory!.Id, "accept");
        return booklet;
    }

    private async Task AccountAsync(
        long id,
        string status,
        string role,
        DateOnly? validUntil = null,
        DateOnly? validFrom = null
    )
    {
        var card = $"93{id}";
        var username = $"cuenta{id}";
        var email = $"{username}@example.test";
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO role (code, name) VALUES ({role}, {role}) ON CONFLICT (code) DO NOTHING;
            INSERT INTO user_status (code, name) VALUES ({status}, {status}) ON CONFLICT (code) DO NOTHING;
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT {id}, {card}, 'Cuenta', 'Ficticia', id FROM person_status WHERE code = 'ACTIVE';
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT {id}, {id}, {username}, {email}, 'hash', id
                FROM user_status WHERE code = {status};
            INSERT INTO user_role (user_id, role_id, valid_from)
                SELECT {id}, id, {validFrom
                ?? new DateOnly(2026, 1, 1)} FROM role WHERE code = {role};
            """
        );
        if (validUntil is { } until)
            await db.Database.ExecuteSqlAsync(
                $"UPDATE user_role SET valid_until = {until} WHERE user_id = {id}"
            );
    }

    private async Task AssertAnswerAsync(long id, HttpStatusCode status, string type)
    {
        foreach (var action in new[] { "accept", "reject" })
        {
            using var response = await client.PostAsync($"{Assignments}/{id}/{action}", null);
            await AssertProblemAsync(response, status, type);
        }
    }

    private async Task AssertCannotReadAsync(long personId, long bookletId)
    {
        Authenticate(personId);
        foreach (var path in new[] { "", "/submissions" })
        {
            using var response = await client.GetAsync($"{Booklets}/{bookletId}{path}");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }
}
