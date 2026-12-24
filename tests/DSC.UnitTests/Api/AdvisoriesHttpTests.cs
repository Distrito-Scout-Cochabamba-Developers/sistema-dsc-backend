using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class AdvisoriesHttpTests(RequirementsPostgres postgres) : BookletHttpHost(postgres)
{
    [Fact]
    public async Task Accept_ActivatesTheBookletAndNotifiesTheLeader()
    {
        var booklet = await StartAsync(beto);

        var accepted = await ActAsync(beto, booklet.Advisory!.Id, "accept");

        Assert.Equal("ACCEPTED", accepted.Status);
        Assert.Equal(["REQUESTED", "ACCEPTED"], accepted.Changes.Select(c => c.Status));
        Assert.Equal(beto, accepted.Changes[1].ChangedBy.PersonId);
        Assert.Equal("Ana Ficticia", accepted.Leader.FullName);
        Assert.Equal("IM I-II", accepted.LevelCode);
        var advisee = Assert.Single(await GetAsync<AdvisoryItem[]>(MyAdvisories));
        Assert.Equal(("ACCEPTED", ana), (advisee.Status, advisee.Leader.PersonId));
        Assert.Equal("IN_PROGRESS", (await BookletAsync(booklet.Id)).Status);
        var notification = Assert.Single(await NotificationsAsync(ana));
        Assert.Equal("ADVISORY_ACCEPTED", notification.Type);
        Assert.Equal("/formacion/cuadernillo", notification.Link);
        Assert.Contains("Beto Ficticia", notification.Text);
    }

    [Theory]
    [InlineData("accept")]
    [InlineData("reject")]
    public async Task OnlyTheRequestedAdvisorAnswersAndOnlyOnce(string action)
    {
        var advisoryId = (await StartAsync(beto)).Advisory!.Id;

        foreach (var outsider in new[] { ana, Carla })
        {
            Authenticate(outsider);
            using var forbidden = await PostAsync(advisoryId, action);
            await AssertProblemAsync(
                forbidden,
                HttpStatusCode.Forbidden,
                "urn:dsc:authorization:forbidden"
            );
        }
        await ActAsync(beto, advisoryId, action);

        foreach (var second in new[] { "accept", "reject" })
        {
            using var repeated = await PostAsync(advisoryId, second);
            await AssertProblemAsync(
                repeated,
                HttpStatusCode.Conflict,
                "urn:dsc:advisory:already-responded"
            );
        }
        Assert.Single(await NotificationsAsync(ana));
    }

    [Fact]
    public async Task AfterARejectionTheLeaderMayAskAgainAndEachRequestNotifies()
    {
        var booklet = await StartAsync(beto);

        var rejected = await ActAsync(beto, booklet.Advisory!.Id, "reject");
        Assert.Equal("REJECTED", rejected.Status);
        var afterRejection = await BookletAsync(booklet.Id);
        Assert.Equal("AWAITING_ADVISOR", afterRejection.Status);
        Assert.Equal("REJECTED", afterRejection.Advisory!.Status);
        var notification = Assert.Single(await NotificationsAsync(ana));
        Assert.Equal("ADVISORY_REJECTED", notification.Type);
        Assert.Equal("/formacion/cuadernillo", notification.Link);

        var again = await RequestAsync(booklet.Id, beto);

        Assert.NotEqual(rejected.Id, again.Id);
        Assert.Equal("REQUESTED", again.Status);
        Assert.Equal(again.Id, (await BookletAsync(booklet.Id)).Advisory!.Id);
        Assert.Equal(
            [
                $"/formacion/asesorias?solicitud={rejected.Id}",
                $"/formacion/asesorias?solicitud={again.Id}",
            ],
            (await NotificationsAsync(beto)).Select(n => n.Link)
        );
    }

    [Theory]
    [InlineData("IM III")]
    [InlineData("ASESOR_PERSONAL_FORMACION")]
    public async Task WithdrawingEitherRequiredLevelRemovesTheAdvisorFromSearchAndNewChoices(
        string levelCode
    )
    {
        Authenticate(ana);
        Assert.Equal([beto, Carla], await AdvisorIdsAsync());

        await WithdrawAsync(Carla, levelCode);

        Assert.Equal([beto], await AdvisorIdsAsync());
        using (
            var start = await client.PostAsJsonAsync(MyBooklets, new { advisorPersonId = Carla })
        )
            await AssertProblemAsync(
                start,
                HttpStatusCode.BadRequest,
                "urn:dsc:advisory:advisor-not-eligible"
            );
        var booklet = await StartAsync(beto);
        await ActAsync(beto, booklet.Advisory!.Id, "reject");
        await AssertRequestAsync(
            ana,
            booklet.Id,
            Carla,
            HttpStatusCode.BadRequest,
            "urn:dsc:advisory:advisor-not-eligible"
        );

        await GrantAsync(Carla, levelCode);

        Assert.Equal([beto, Carla], await AdvisorIdsAsync());
        Assert.Equal("REQUESTED", (await RequestAsync(booklet.Id, Carla)).Status);
    }

    [Theory]
    [InlineData("IM III")]
    [InlineData("ASESOR_PERSONAL_FORMACION")]
    public async Task AcceptingWithoutARequiredLevelCancelsTheRequestAndTheLeaderChoosesAgain(
        string levelCode
    )
    {
        var booklet = await StartAsync(beto);
        var advisoryId = booklet.Advisory!.Id;
        await WithdrawAsync(beto, levelCode);

        await AssertCancelledAsync(advisoryId, "accept");

        var after = await BookletAsync(booklet.Id);
        Assert.Equal(("AWAITING_ADVISOR", "CANCELLED"), (after.Status, after.Advisory!.Status));
        var change = after.Advisory.Changes[^1];
        Assert.Equal(("CANCELLED", beto), (change.Status, change.ChangedBy.PersonId));
        Assert.False(string.IsNullOrWhiteSpace(change.Reason));
        var notification = Assert.Single(await NotificationsAsync(ana));
        Assert.Equal("ADVISORY_CANCELLED", notification.Type);
        Assert.Equal("/formacion/cuadernillo", notification.Link);

        await GrantAsync(beto, levelCode);
        await AssertCancelledAsync(advisoryId, "accept");
        await AssertCancelledAsync(advisoryId, "reject");
        Assert.Single(await NotificationsAsync(ana));

        var again = await RequestAsync(booklet.Id, beto);
        await ActAsync(beto, again.Id, "accept");
        Assert.Equal("IN_PROGRESS", (await BookletAsync(booklet.Id)).Status);
    }

    [Fact]
    public async Task RejectingDoesNotRequireTheLevels()
    {
        var booklet = await StartAsync(beto);
        await WithdrawAsync(beto, "IM III");

        var rejected = await ActAsync(beto, booklet.Advisory!.Id, "reject");

        Assert.Equal("REJECTED", rejected.Status);
        Assert.Equal("ADVISORY_REJECTED", Assert.Single(await NotificationsAsync(ana)).Type);
    }

    [Fact]
    public async Task SimultaneousAnswersWithoutTheLevelsCloseTheRequestAndNotifyOnce()
    {
        var booklet = await StartAsync(beto);
        await WithdrawAsync(beto, "IM III");
        Authenticate(beto);

        var answers = await Task.WhenAll(
            Enumerable
                .Range(0, 6)
                .Select(i => PostAsync(booklet.Advisory!.Id, i % 2 == 0 ? "accept" : "reject"))
        );

        var advisory = (await BookletAsync(booklet.Id)).Advisory!;
        Assert.Contains(advisory.Status, new[] { "CANCELLED", "REJECTED" });
        Assert.Equal(["REQUESTED", advisory.Status], advisory.Changes.Select(c => c.Status));
        Assert.Equal(
            advisory.Status == "REJECTED" ? 1 : 0,
            answers.Count(r => r.StatusCode == HttpStatusCode.OK)
        );
        Assert.All(
            answers.Where(r => r.StatusCode != HttpStatusCode.OK),
            r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode)
        );
        Assert.Equal(
            $"ADVISORY_{advisory.Status}",
            Assert.Single(await NotificationsAsync(ana)).Type
        );
    }

    [Fact]
    public async Task ALevelWithdrawnWhileTheAcceptanceWaitsForTheBookletStillCancelsTheRequest()
    {
        var booklet = await StartAsync(beto);
        await using var otherDb = postgres.Open(db.Database.GetConnectionString()!);
        await using var transaction = await otherDb.Database.BeginTransactionAsync();
        await otherDb.Database.ExecuteSqlAsync(
            $"SELECT id FROM booklet WHERE id = {booklet.Id} FOR UPDATE"
        );

        Authenticate(beto);
        var accepting = PostAsync(booklet.Advisory!.Id, "accept");
        await Task.Delay(300);
        Assert.False(accepting.IsCompleted);
        await WithdrawAsync(beto, "IM III");
        await transaction.CommitAsync();

        using var response = await accepting;
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "urn:dsc:advisory:cancelled");
        Assert.Equal("CANCELLED", (await BookletAsync(booklet.Id)).Advisory!.Status);
    }

    private async Task AssertCancelledAsync(long advisoryId, string action)
    {
        Authenticate(beto);
        using var response = await PostAsync(advisoryId, action);
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "urn:dsc:advisory:cancelled");
    }

    private async Task<long[]> AdvisorIdsAsync() =>
        (await GetAsync<PersonItem[]>("/api/v1/training-advisors"))
            .Select(advisor => advisor.PersonId)
            .Order()
            .ToArray();

    private Task WithdrawAsync(long personId, string levelCode) =>
        db.Database.ExecuteSqlAsync(
            $"""
            UPDATE scout_leader_training_level
            SET withdrawn_at = now(), withdrawn_by_user_id = {GrantingUser}, withdrawal_reason = 'Error'
            WHERE person_id = {personId} AND withdrawn_at IS NULL
                AND training_level_id = (SELECT id FROM training_level WHERE code = {levelCode})
            """
        );

    [Fact]
    public async Task Request_IsOnlyForTheLeaderWithAnEligibleAdvisorAndNoOpenAdvisory()
    {
        var booklet = await StartAsync(beto);
        await AssertRequestAsync(
            ana,
            booklet.Id,
            Carla,
            HttpStatusCode.Conflict,
            "urn:dsc:advisory:open-already-exists"
        );
        await ActAsync(beto, booklet.Advisory!.Id, "reject");

        await AssertRequestAsync(
            beto,
            booklet.Id,
            Carla,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
        await AssertRequestAsync(
            ana,
            booklet.Id,
            Dora,
            HttpStatusCode.BadRequest,
            "urn:dsc:advisory:advisor-not-eligible"
        );
        await AssertRequestAsync(
            ana,
            booklet.Id,
            ana,
            HttpStatusCode.BadRequest,
            "urn:dsc:advisory:self-not-allowed"
        );
        await AssertRequestAsync(ana, booklet.Id, null, HttpStatusCode.BadRequest, null);
        await AssertRequestAsync(
            ana,
            999,
            beto,
            HttpStatusCode.NotFound,
            "urn:dsc:booklet:not-found"
        );
        await SetBookletStatusAsync(booklet.Id, "NOT_APPROVED");
        await AssertRequestAsync(
            ana,
            booklet.Id,
            Carla,
            HttpStatusCode.Conflict,
            "urn:dsc:booklet:closed"
        );
    }

    private async Task AssertRequestAsync(
        long actor,
        long bookletId,
        long? advisorPersonId,
        HttpStatusCode status,
        string? type
    )
    {
        Authenticate(actor);
        using var response = await client.PostAsJsonAsync(
            $"{Booklets}/{bookletId}/advisories",
            new { advisorPersonId }
        );
        await AssertProblemAsync(response, status, type);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EitherPartyTerminatesAndTheOtherIsNotified(bool byLeader)
    {
        var booklet = await StartAsync(beto);
        var advisoryId = booklet.Advisory!.Id;
        await ActAsync(beto, advisoryId, "accept");
        var (actor, other) = byLeader ? (ana, beto) : (beto, ana);

        var terminated = await ActAsync(
            actor,
            advisoryId,
            "terminate",
            new { reason = " Cambio de horario " }
        );

        Assert.Equal("TERMINATED", terminated.Status);
        var last = terminated.Changes[^1];
        Assert.Equal((actor, "Cambio de horario"), (last.ChangedBy.PersonId, last.Reason));
        Assert.Equal("AWAITING_ADVISOR", (await BookletAsync(booklet.Id)).Status);
        var notification = (await NotificationsAsync(other))[^1];
        Assert.Equal("ADVISORY_TERMINATED", notification.Type);
        Assert.Equal(
            byLeader ? "/formacion/asesorias" : "/formacion/cuadernillo",
            notification.Link
        );
        Assert.DoesNotContain(
            await NotificationsAsync(actor),
            n => n.Type == "ADVISORY_TERMINATED"
        );
        Assert.Equal("REQUESTED", (await RequestAsync(booklet.Id, Carla)).Status);
    }

    [Fact]
    public async Task Terminate_WithoutBodyKeepsTheApprovedThirdSubmissionAndAdmitsAnotherAdvisor()
    {
        var booklet = await StartAsync(beto);
        await ActAsync(beto, booklet.Advisory!.Id, "accept");
        await SetBookletStatusAsync(booklet.Id, "THIRD_SUBMISSION_APPROVED");

        var terminated = await ActAsync(ana, booklet.Advisory.Id, "terminate");

        Assert.Null(terminated.Changes[^1].Reason);
        Assert.Equal("THIRD_SUBMISSION_APPROVED", (await BookletAsync(booklet.Id)).Status);
        var replacement = await RequestAsync(booklet.Id, Carla);
        await ActAsync(Carla, replacement.Id, "accept");
        var final = await BookletAsync(booklet.Id);
        Assert.Equal("THIRD_SUBMISSION_APPROVED", final.Status);
        Assert.Equal(
            (Carla, "ACCEPTED"),
            (final.Advisory!.Advisor.PersonId, final.Advisory.Status)
        );
    }

    [Fact]
    public async Task Terminate_RejectsOutsidersInactiveAdvisoriesAndLongReasons()
    {
        var advisoryId = (await StartAsync(beto)).Advisory!.Id;
        using (var pending = await PostAsync(advisoryId, "terminate"))
            await AssertProblemAsync(
                pending,
                HttpStatusCode.Conflict,
                "urn:dsc:advisory:not-active"
            );
        await ActAsync(beto, advisoryId, "accept");

        using (
            var tooLong = await PostAsync(
                advisoryId,
                "terminate",
                new { reason = new string('a', 501) }
            )
        )
            await AssertProblemAsync(
                tooLong,
                HttpStatusCode.BadRequest,
                "urn:dsc:advisory:invalid-reason"
            );
        Authenticate(Carla);
        using (var outsider = await PostAsync(advisoryId, "terminate"))
            Assert.Equal(HttpStatusCode.Forbidden, outsider.StatusCode);
        Authenticate(Eva, TrainingManager);
        using (var supervision = await PostAsync(advisoryId, "terminate"))
            Assert.Equal(HttpStatusCode.Forbidden, supervision.StatusCode);
    }

    [Fact]
    public async Task SimultaneousAnswersAndRequestsHaveASingleWinner()
    {
        var booklet = await StartAsync(beto);
        Authenticate(beto);
        var answers = await Task.WhenAll(
            Enumerable
                .Range(0, 6)
                .Select(i => PostAsync(booklet.Advisory!.Id, i % 2 == 0 ? "accept" : "reject"))
        );
        Assert.Single(answers, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(5, answers.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(await NotificationsAsync(ana));

        if ((await BookletAsync(booklet.Id)).Status == "IN_PROGRESS")
            await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        Authenticate(ana);
        var requests = await Task.WhenAll(
            Enumerable
                .Range(0, 6)
                .Select(i =>
                    client.PostAsJsonAsync(
                        $"{Booklets}/{booklet.Id}/advisories",
                        new { advisorPersonId = i % 2 == 0 ? beto : Carla }
                    )
                )
        );
        Assert.Single(requests, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(5, requests.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(2, await db.Advisories.CountAsync());
    }

    [Fact]
    public async Task MyAdvisories_ListsOnlyThoseOfTheAdvisor()
    {
        var booklet = await StartAsync(beto);
        await ActAsync(beto, booklet.Advisory!.Id, "reject");
        var second = await RequestAsync(booklet.Id, Carla);

        Authenticate(Carla);
        Assert.Equal(second.Id, Assert.Single(await GetAsync<AdvisoryItem[]>(MyAdvisories)).Id);
        Authenticate(ana);
        Assert.Empty(await GetAsync<AdvisoryItem[]>(MyAdvisories));
        Authenticate(null);
        using var withoutPerson = await client.GetAsync(MyAdvisories);
        Assert.Equal(HttpStatusCode.Forbidden, withoutPerson.StatusCode);
    }

    [Theory]
    [InlineData(TrainingManager)]
    [InlineData(AdultsCoordinator)]
    public async Task Supervision_SeesEveryAdvisoryWithItsHistory(string role)
    {
        var booklet = await StartAsync(beto);
        await ActAsync(beto, booklet.Advisory!.Id, "accept");
        await ActAsync(beto, booklet.Advisory.Id, "terminate", new { reason = "Viaje" });
        var second = await RequestAsync(booklet.Id, Carla);
        await ActAsync(Carla, second.Id, "accept");
        await ActAsync(ana, second.Id, "terminate");
        var third = await RequestAsync(booklet.Id, beto);
        await SetBookletStatusAsync(booklet.Id, "THIRD_SUBMISSION_APPROVED");
        var other = await StartAsync(beto);

        Authenticate(Eva, role);
        var all = await GetAsync<AdvisoryItem[]>(Advisories);
        var ofBooklet = await GetAsync<AdvisoryItem[]>($"{Advisories}?bookletId={booklet.Id}");

        Assert.Equal(
            [other.Advisory!.Id, third.Id, second.Id, booklet.Advisory.Id],
            all.Select(a => a.Id)
        );
        Assert.Equal([third.Id, second.Id, booklet.Advisory.Id], ofBooklet.Select(a => a.Id));
        Assert.Equal(
            (ana, null),
            (ofBooklet[1].Changes[^1].ChangedBy.PersonId, ofBooklet[1].Changes[^1].Reason)
        );
        Assert.Equal(
            (beto, "Viaje"),
            (ofBooklet[2].Changes[^1].ChangedBy.PersonId, ofBooklet[2].Changes[^1].Reason)
        );
        Assert.Empty(await GetAsync<AdvisoryItem[]>($"{Advisories}?bookletId=999"));
    }

    [Theory]
    [InlineData("SCOUT_LEADER")]
    [InlineData("ADMIN")]
    public async Task AllAdvisories_AreOnlyForSupervision(string role)
    {
        Authenticate(ana, role);
        using var response = await client.GetAsync(Advisories);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("accept")]
    [InlineData("reject")]
    [InlineData("terminate")]
    public async Task UnknownAdvisoryIsNotFoundAndAnonymousIsUnauthorized(string action)
    {
        using (var anonymous = await PostAsync(999, action))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Authenticate(beto);
        using var response = await PostAsync(999, action);
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "urn:dsc:advisory:not-found");
    }
}
