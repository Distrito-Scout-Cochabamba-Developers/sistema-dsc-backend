using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 6")]
public class BookletStartHttpTests(RequirementsPostgres postgres) : BookletHttpHost(postgres)
{
    private Task<HttpResponseMessage> PostStartAsync(object body) =>
        client.PostAsJsonAsync(MyBooklets, body);

    [Fact]
    public async Task LeaderWithoutLevelsCanStartTheFirstLevel()
    {
        Authenticate(ana);

        var mine = await GetAsync<MyBookletsItem>(MyBooklets);

        Assert.Equal(new StartItem(true, "IM I-II", "Insignia de Madera I-II", null), mine.Start);
        Assert.Empty(mine.Booklets);
    }

    [Fact]
    public async Task LeaderWithTheFirstLevelStartsTheThird()
    {
        await GrantAsync(ana, "IM I-II");
        Authenticate(ana);
        var mine = await GetAsync<MyBookletsItem>(MyBooklets);
        Assert.Equal(new StartItem(true, "IM III", "Insignia de Madera III", null), mine.Start);

        var booklet = await StartAsync(beto);

        Assert.Equal("IM III", booklet.LevelCode);
        Assert.Equal(2, booklet.DeadlineRules.Cycles);
    }

    [Fact]
    public async Task LeaderWithTheThirdLevelCannotStart()
    {
        await GrantAsync(ana, "IM III");
        Authenticate(ana);

        var mine = await GetAsync<MyBookletsItem>(MyBooklets);
        using var response = await PostStartAsync(new { advisorPersonId = beto });

        Assert.Equal(new StartItem(false, null, null, "LEVEL_COMPLETED"), mine.Start);
        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:booklet:level-completed"
        );
    }

    [Fact]
    public async Task Start_CreatesTheBookletAwaitingAdvisorAndNotifiesTheAdvisor()
    {
        Authenticate(ana);
        using var response = await PostStartAsync(new { advisorPersonId = beto });
        var booklet = await ReadAsync<BookletItem>(response, HttpStatusCode.Created);

        Assert.EndsWith($"{Booklets}/{booklet.Id}", response.Headers.Location!.ToString());
        Assert.Equal(new PersonItem(ana, "Ana Ficticia"), booklet.Leader);
        Assert.Equal("IM I-II", booklet.LevelCode);
        Assert.Equal("Insignia de Madera I-II", booklet.LevelName);
        Assert.Equal("AWAITING_ADVISOR", booklet.Status);
        Assert.Null(booklet.Branch);
        Assert.Null(booklet.LeaderCurrentBranch);
        Assert.False(booklet.BranchUpdatePending);
        Assert.Null(booklet.Reviewer);
        Assert.Null(booklet.KeyDates);
        Assert.Null(booklet.NextSubmission);
        Assert.Empty(booklet.Submissions);
        Assert.Equal(new DeadlineRulesItem(6, 8, 12, 1, 21, 1), booklet.DeadlineRules);
        var advisory = booklet.Advisory!;
        Assert.Equal(booklet.Id, advisory.BookletId);
        Assert.Equal("REQUESTED", advisory.Status);
        Assert.Equal(new PersonItem(beto, "Beto Ficticia"), advisory.Advisor);
        Assert.Equal(booklet.Leader, Assert.Single(advisory.Changes).ChangedBy);

        var reread = await BookletAsync(booklet.Id);
        Assert.Equal(advisory.Id, reread.Advisory!.Id);
        var mine = await GetAsync<MyBookletsItem>(MyBooklets);
        Assert.Equal(booklet.Id, Assert.Single(mine.Booklets).Id);
        Assert.Equal(new StartItem(false, null, null, "THIRD_SUBMISSION_REQUIRED"), mine.Start);

        var notification = Assert.Single(await NotificationsAsync(beto));
        Assert.Equal("ADVISORY_REQUESTED", notification.Type);
        Assert.Equal($"/formacion/asesorias?solicitud={advisory.Id}", notification.Link);
        Assert.Contains("Ana Ficticia", notification.Text);
        Assert.Empty(await NotificationsAsync(ana));
    }

    [Fact]
    public async Task ASecondBookletRequiresTheThirdSubmissionOfTheFirst()
    {
        var first = await StartAsync(beto);
        using (var rejected = await PostStartAsync(new { advisorPersonId = beto }))
            await AssertProblemAsync(
                rejected,
                HttpStatusCode.Conflict,
                "urn:dsc:booklet:third-submission-required"
            );

        await SetBookletStatusAsync(first.Id, "THIRD_SUBMISSION_APPROVED");
        var second = await StartAsync(beto);

        Assert.Equal("IM III", second.LevelCode);
        var mine = await GetAsync<MyBookletsItem>(MyBooklets);
        Assert.Equal(
            ["AWAITING_ADVISOR", "THIRD_SUBMISSION_APPROVED"],
            mine.Booklets.Select(b => b.Status)
        );
        Assert.Equal("BOOKLET_ACTIVE", mine.Start.BlockedReason);
        using var third = await PostStartAsync(new { advisorPersonId = beto });
        await AssertProblemAsync(third, HttpStatusCode.Conflict, "urn:dsc:booklet:already-active");
    }

    [Fact]
    public async Task Start_WaitsForAnotherStartOfTheSameLeaderEvenIfTheLevelChangedMeanwhile()
    {
        // Un inicio previo calienta el host: en frío tardaría más que la espera y ocultaría la carrera.
        await StartAsync(beto);
        await db.Database.ExecuteSqlAsync($"DELETE FROM advisory; DELETE FROM booklet;");
        await GrantAsync(ana, "IM I-II");
        await using var other = postgres.Open(db.Database.GetConnectionString()!);
        await using var firstStart = await other.Database.BeginTransactionAsync();
        await other.Database.ExecuteSqlAsync(
            $"""
            SELECT 1 FROM scout_leader WHERE person_id = {ana} FOR UPDATE;
            INSERT INTO booklet (leader_person_id, training_level_id, status, started_at)
                SELECT {ana}, id, 'AWAITING_ADVISOR', now() FROM training_level WHERE code = 'IM I-II';
            """
        );
        // El nivel ya es visible, pero el primer inicio sigue sin confirmar.
        Authenticate(ana);
        var second = PostStartAsync(new { advisorPersonId = beto });
        var finishedEarly =
            await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(2))) == second;
        await firstStart.CommitAsync();

        using var response = await second;
        Assert.False(finishedEarly);
        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:booklet:already-active"
        );
        Assert.Single((await GetAsync<MyBookletsItem>(MyBooklets)).Booklets);
    }

    [Theory]
    [InlineData(Dora, "urn:dsc:advisory:advisor-not-eligible")]
    [InlineData(Eva, "urn:dsc:advisory:advisor-not-eligible")]
    [InlineData(987654L, "urn:dsc:advisory:advisor-not-eligible")]
    [InlineData(null, null)]
    public async Task Start_WithAnIneligibleAdvisorCreatesNothing(
        long? advisorPersonId,
        string? type
    )
    {
        Authenticate(ana);

        using var response = await PostStartAsync(new { advisorPersonId });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, type);
        Assert.Empty((await GetAsync<MyBookletsItem>(MyBooklets)).Booklets);
    }

    [Fact]
    public async Task Start_CannotChooseOneself()
    {
        Authenticate(ana);

        using var response = await PostStartAsync(new { advisorPersonId = ana });

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:advisory:self-not-allowed"
        );
    }

    [Fact]
    public async Task SimultaneousStartsCreateASingleBooklet()
    {
        Authenticate(ana);

        var responses = await Task.WhenAll(
            Enumerable
                .Range(0, 8)
                .Select(i => PostStartAsync(new { advisorPersonId = i % 2 == 0 ? beto : Carla }))
        );

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await db.Booklets.CountAsync());
        Assert.Equal(1, await db.Advisories.CountAsync());
        Assert.Equal(1, await db.Notifications.CountAsync());
        foreach (var response in responses)
            response.Dispose();
    }

    [Theory]
    [InlineData("SCOUTS", 6)]
    [InlineData("ROVERS", 8)]
    public async Task DeadlineRulesFollowTheCurrentBranchOfTheLeader(
        string branchCode,
        int deadlineMeeting
    )
    {
        Authenticate(ana);
        await CreateAsync(Write(branchCode));

        var booklet = await StartAsync(beto);

        Assert.Equal(branchCode, booklet.LeaderCurrentBranch!.Code);
        Assert.Equal(deadlineMeeting, booklet.DeadlineRules.DeadlineMeeting);
        Assert.Null(booklet.DeadlineRules.RoversDeadlineMeeting);
    }

    [Fact]
    public async Task BranchUpdateIsPendingWhileTheRejectedBranchIsStillCurrent()
    {
        Authenticate(ana);
        await CreateAsync(Write("SCOUTS"));
        var booklet = await StartAsync(beto);

        await db.Database.ExecuteSqlAsync(
            $"UPDATE booklet SET branch_rejected_at = now(), rejected_branch_id = (SELECT id FROM branch WHERE code = 'SCOUTS')"
        );
        Assert.True((await BookletAsync(booklet.Id)).BranchUpdatePending);

        await db.Database.ExecuteSqlAsync(
            $"UPDATE booklet SET rejected_branch_id = (SELECT id FROM branch WHERE code = 'ROVERS')"
        );
        Assert.False((await BookletAsync(booklet.Id)).BranchUpdatePending);
    }

    [Fact]
    public async Task OnlyTheLeaderTheAcceptedAdvisorAndSupervisionSeeTheBooklet()
    {
        var booklet = await StartAsync(beto);
        var path = $"{Booklets}/{booklet.Id}";

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(beto));
        await ActAsync(beto, booklet.Advisory!.Id, "accept");

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(ana));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(beto));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(Eva, TrainingManager));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(Eva, AdultsCoordinator));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(Carla));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(Eva, "ADMIN"));

        await ActAsync(ana, booklet.Advisory.Id, "terminate");
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(beto));

        async Task<HttpStatusCode> StatusAsync(long personId, string role = "SCOUT_LEADER")
        {
            Authenticate(personId, role);
            using var response = await client.GetAsync(path);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task UnknownBookletIsNotFound()
    {
        Authenticate(ana);
        using var response = await client.GetAsync($"{Booklets}/999");
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "urn:dsc:booklet:not-found");
    }

    [Fact]
    public async Task RequiresAnAuthenticatedLeader()
    {
        using (var anonymous = await client.GetAsync(MyBooklets))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        Authenticate(null);
        using (var withoutPerson = await client.GetAsync(MyBooklets))
            Assert.Equal(HttpStatusCode.Forbidden, withoutPerson.StatusCode);

        Authenticate(Eva);
        using (var notLeader = await client.GetAsync(MyBooklets))
            Assert.Equal(HttpStatusCode.NotFound, notLeader.StatusCode);
        using var start = await PostStartAsync(new { advisorPersonId = beto });
        Assert.Equal(HttpStatusCode.NotFound, start.StatusCode);
    }
}
