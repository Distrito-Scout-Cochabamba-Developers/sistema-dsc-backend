using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>Historia 6.2 (#152): pendientes (#305) y confirmación de nivel por lotes (#306).</summary>
[Collection("Training requirements PostgreSQL 2")]
public class LevelConfirmationHttpTests(RequirementsPostgres postgres)
    : ThirdSubmissionHttpHost(postgres)
{
    private const string Confirmations = "/api/v1/level-confirmations";
    private const string Pending = Confirmations + "/pending";
    private const string NotPending = "urn:dsc:level-confirmation:not-pending";
    private const string Granted = "LEVEL_GRANTED";

    private sealed record PendingItem(
        long BookletId,
        PersonItem Leader,
        string LevelCode,
        string LevelName,
        BranchItem? Branch,
        string? ScoutGroup,
        PersonItem? Advisor,
        DateTime ApprovedAt,
        ModuleCheckItem ModuleCheck
    );

    private sealed record Result(long[] ConfirmedBookletIds, long[] PendingBookletIds);

    private sealed record ClosureItem(
        string Status,
        string? Reason,
        PersonItem ClosedBy,
        DateTime ClosedAt
    );

    private sealed record ClosedBooklet(string Status, PersonItem? Reviewer, ClosureItem? Closure);

    private sealed record LevelItem(
        string LevelCode,
        string GrantedOn,
        string Origin,
        PersonItem GrantedBy
    );

    private sealed record UseItem(string LevelCode, string ConfirmedOn);

    private sealed record HistoryModule(
        long ModuleId,
        bool Approved,
        bool PresentableToday,
        UseItem[] UsedInLevels,
        string? ReservedForLevelCode
    );

    private sealed record History(LevelItem[] Levels, HistoryModule[] Modules);

    private sealed record AssignmentChange(string Status);

    private sealed record DetailAssignment(
        PersonItem Reviewer,
        string Status,
        AssignmentChange[] Changes
    );

    private sealed record Detail(DetailAssignment[] ReviewAssignments);

    private sealed record TrackedBooklet(long Id, PersonItem? Reviewer);

    private sealed record TrackingOptions(PersonItem[] Reviewers);

    private sealed record Tracking(TrackedBooklet[] Items, TrackingOptions Options);

    private sealed record Candidate(long PersonId, int ActiveReviews);

    [Fact]
    public async Task PendingListsOnlyBookletsWithTheThirdApprovedAndTheirCheck()
    {
        await LoadAsync(Hugo, 1);
        await LoadAsync(Hugo, 1, "NOT_APPROVED");
        await ApproveAsync(Recent, Legal, Tierra);
        var booklet = await ApprovedThirdAsync(Legal, Tierra);
        var other = Assert.Single(await PendingOfOthersAsync(1));
        AsManager();

        var pending = await GetAsync<PendingItem[]>(Pending);

        Assert.Equal([booklet.Id, other], pending.Select(p => p.BookletId).Order());
        var item = pending.Single(p => p.BookletId == booklet.Id);
        Assert.Equal(ana, item.Leader.PersonId);
        Assert.Equal(("IM I-II", "Insignia de Madera I-II"), (item.LevelCode, item.LevelName));
        Assert.Equal("CUBS", item.Branch!.Code);
        Assert.Equal("Tunari", item.ScoutGroup);
        Assert.Equal(beto, item.Advisor!.PersonId);
        Assert.Equal(now.UtcDateTime, item.ApprovedAt.ToUniversalTime());
        Assert.Equal([Legal, Tierra], IdsOf(item.ModuleCheck));
        Assert.False(item.ModuleCheck.MeetsRequirement);
        var withoutData = pending.Single(p => p.BookletId == other);
        Assert.Null(withoutData.ScoutGroup);
        Assert.Null(withoutData.Advisor);
    }

    [Fact]
    public async Task Scenario1_ConfirmsThreeOfFiveAndTheOtherTwoStayPending()
    {
        var ids = await PendingOfOthersAsync(5);

        using var response = await DecideAsync([
            .. ids.Take(3).Reverse().Select(id => (id, "CONFIRM")),
            .. ids.Skip(3).Select(id => (id, "NOT_YET")),
        ]);

        var result = await ReadAsync<Result>(response, HttpStatusCode.OK);
        Assert.Equal(ids[..3], result.ConfirmedBookletIds.Order());
        Assert.Equal(ids[3..], result.PendingBookletIds.Order());
        Assert.Equal(ids[3..], await PendingIdsAsync());
        foreach (var id in ids[..3])
        {
            var level = Assert.Single((await HistoryAsync(id)).Levels);
            Assert.Equal(
                ("IM I-II", "2027-03-06", "LEVEL_CONFIRMATION", Eva),
                (level.LevelCode, level.GrantedOn, level.Origin, level.GrantedBy.PersonId)
            );
            AsManager();
            var closed = await GetAsync<ClosedBooklet>($"{Booklets}/{id}");
            Assert.Equal("LEVEL_CONFIRMED", closed.Status);
            Assert.Equal(Hugo, closed.Reviewer!.PersonId);
            Assert.Equal(
                ("LEVEL_CONFIRMED", Eva),
                (closed.Closure!.Status, closed.Closure.ClosedBy.PersonId)
            );
            Assert.Equal(now.UtcDateTime, closed.Closure.ClosedAt.ToUniversalTime());
        }
        foreach (var id in ids[3..])
            Assert.Empty((await HistoryAsync(id)).Levels);
    }

    [Fact]
    public async Task Scenario2_UsedVoluntaryModulesAreNotPresentableForTheNextLevelUntilTheLevelIsWithdrawn()
    {
        await ApproveAsync(Recent, Legal, Tierra, Equipos);
        var booklet = await ApprovedThirdAsync(Legal, Tierra, Equipos);
        await ConfirmedAsync(booklet.Id);

        Assert.Equal(
            2,
            await ScalarAsync("SELECT count(*) AS \"Value\" FROM voluntary_module_use")
        );
        var next = await StartAsync(beto);
        Assert.Equal("IM III", next.LevelCode);
        await ActAsync(beto, next.Advisory!.Id, "accept");
        await AssertPresentableAsync(next.Id, Legal);
        var modules = (await HistoryAsync(ana)).Modules.ToDictionary(m => m.ModuleId);
        Assert.Equal([new UseItem("IM I-II", "2027-03-06")], modules[Legal].UsedInLevels);
        Assert.True(modules[Legal].PresentableToday);
        foreach (var used in new[] { modules[Tierra], modules[Equipos] })
        {
            Assert.Equal([new UseItem("IM I-II", "2027-03-06")], used.UsedInLevels);
            Assert.False(used.PresentableToday);
        }

        await WithdrawLevelsAsync();

        await AssertPresentableAsync(next.Id, Legal, Tierra, Equipos);
        Assert.All(
            (await HistoryAsync(ana)).Modules,
            m => Assert.True(m is { PresentableToday: true, UsedInLevels: [] })
        );
    }

    [Fact]
    public async Task TheHistoryFollowsAReservedVoluntaryModuleUntilItsLevelIsWithdrawn()
    {
        await ApproveAsync(Recent, Legal, Tierra, Equipos);
        await ApproveAsync("2026-01-01", Tierra);
        var first = await ReadyForThirdAsync();
        await ReviewedAsync(await ThirdAsync(first.Id, 1, Legal, Tierra));
        var second = await AnotherReadyForThirdAsync();
        Assert.Equal("IM III", second.LevelCode);

        await AssertPresentableAsync(second.Id, Legal, Equipos);
        await AssertHistoryAsync(Tierra, 2, presentable: false, reservedFor: "IM I-II");
        await AssertHistoryAsync(Equipos, 1, presentable: true);
        await AssertHistoryAsync(Legal, 1, presentable: true);

        var resent = await ThirdAsync(first.Id, 2, Legal, Equipos);

        await AssertPresentableAsync(second.Id, Legal, Tierra);
        await AssertHistoryAsync(Tierra, 2, presentable: true);
        await AssertHistoryAsync(Equipos, 1, presentable: false, reservedFor: "IM I-II");

        await ReviewedAsync(resent, "APPROVED");
        await ConfirmedAsync(first.Id);

        await AssertPresentableAsync(second.Id, Legal, Tierra);
        await AssertHistoryAsync(Tierra, 2, presentable: true);
        await AssertHistoryAsync(Equipos, 1, presentable: false, usedIn: "IM I-II");

        await WithdrawLevelsAsync();

        await AssertPresentableAsync(second.Id, Legal, Tierra, Equipos);
        await AssertHistoryAsync(Equipos, 1, presentable: true);
    }

    [Fact]
    public async Task AMandatoryModuleShowsEveryCurrentLevelItWasUsedIn()
    {
        await ApproveAsync(Recent, Legal, Tierra);
        var first = await ApprovedThirdAsync(Legal, Tierra);
        await ConfirmedAsync(first.Id);
        var second = await AnotherReadyForThirdAsync();
        await ReviewedAsync(await ThirdAsync(second.Id, 1, Legal), "APPROVED");
        await ConfirmedAsync(second.Id);

        var modules = (await HistoryAsync(ana)).Modules.ToDictionary(m => m.ModuleId);

        Assert.Equal(
            ["IM I-II", "IM III"],
            modules[Legal].UsedInLevels.Select(use => use.LevelCode).Order()
        );
        Assert.True(modules[Legal].PresentableToday);
        Assert.Equal(["IM I-II"], modules[Tierra].UsedInLevels.Select(use => use.LevelCode));
    }

    [Fact]
    public async Task AModuleUsedAsMandatoryStaysPresentableWhereItIsVoluntary()
    {
        await ApproveAsync(Recent, Legal);
        var first = await ApprovedThirdAsync(Legal);
        await ConfirmedAsync(first.Id);
        var second = await AnotherReadyForThirdAsync();
        Assert.Equal("IM III", second.LevelCode);
        await db.Database.ExecuteSqlAsync(
            $"""
            DELETE FROM training_level_mandatory_module m
            USING training_level_requirement r, training_level l
            WHERE r.id = m.training_level_requirement_id AND l.id = r.training_level_id
                AND l.code = 'IM III' AND m.training_module_id = {Legal}
            """
        );

        await AssertPresentableAsync(second.Id, Legal);
    }

    [Fact]
    public async Task ClosingABookletAsNotApprovedFreesItsReservedModulesInTheHistory()
    {
        await ApproveAsync(Recent, Tierra);
        var booklet = await ReadyForThirdAsync();
        await ThirdAsync(booklet.Id, 1, Tierra);
        await AssertHistoryAsync(Tierra, 1, presentable: false, reservedFor: "IM I-II");

        AsManager();
        using var closed = await client.PostAsJsonAsync(
            $"{Booklets}/{booklet.Id}/not-approved",
            new { reason = "La práctica no concluyó." }
        );

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        await AssertHistoryAsync(Tierra, 1, presentable: true);
    }

    [Fact]
    public async Task TheReviewerOfAConfirmedBookletStaysAcceptedAndVisibleWithoutCountingAsLoad()
    {
        var booklet = await ApprovedThirdAsync();

        await ConfirmedAsync(booklet.Id);

        AsManager();
        var detail = await GetAsync<Detail>($"{Booklets}/{booklet.Id}/detail");
        var assignment = Assert.Single(detail.ReviewAssignments);
        Assert.Equal((Hugo, "ACCEPTED"), (assignment.Reviewer.PersonId, assignment.Status));
        Assert.Equal(["PENDING", "ACCEPTED"], assignment.Changes.Select(c => c.Status));
        var tracking = await GetAsync<Tracking>($"{Booklets}/tracking?reviewerPersonId={Hugo}");
        var tracked = Assert.Single(tracking.Items);
        Assert.Equal((booklet.Id, Hugo), (tracked.Id, tracked.Reviewer!.PersonId));
        Assert.Equal(Hugo, Assert.Single(tracking.Options.Reviewers).PersonId);
        Assert.Equal("ACCEPTED", Assert.Single(await AssignmentsAsync(Hugo)).Status);

        var other = Assert.Single(await LoadAsync(Iris, 1));
        AsManager();
        var candidates = await GetAsync<Candidate[]>($"{Booklets}/{other}/reviewer-candidates");
        Assert.Equal(new Candidate(Hugo, 0), Assert.Single(candidates));
    }

    [Fact]
    public async Task ANotApprovedAttemptOfAUsedModuleIsNotShownAsUsed()
    {
        await FailAsync(Tierra);
        await ApproveAsync(Recent, Tierra);
        var booklet = await ApprovedThirdAsync(Tierra);

        await ConfirmedAsync(booklet.Id);

        var attempts = (await HistoryAsync(ana)).Modules;
        Assert.Equal(2, attempts.Length);
        Assert.Equal(
            [new UseItem("IM I-II", "2027-03-06")],
            Assert.Single(attempts, m => m.Approved).UsedInLevels
        );
        Assert.Empty(Assert.Single(attempts, m => !m.Approved).UsedInLevels);
    }

    [Fact]
    public async Task Scenario3_TheLeaderAndTheCurrentAdvisorAreNotifiedOnce()
    {
        var booklet = await ApprovedThirdAsync();
        await ConfirmedAsync(booklet.Id);

        Assert.Equal(
            "/formacion/cuadernillo",
            Assert.Single(await NotificationsAsync(ana, Granted)).Link
        );
        Assert.Equal(
            "/formacion/asesorias",
            Assert.Single(await NotificationsAsync(beto, Granted)).Link
        );
    }

    [Fact]
    public async Task WithoutACurrentAdvisorTheOneWhoMadeTheThirdSubmissionIsNotified()
    {
        var booklet = await ApprovedThirdAsync();
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        var request = await RequestAsync(booklet.Id, Carla);
        await ActAsync(Carla, request.Id, "accept");
        await ActAsync(Carla, request.Id, "terminate");

        await ConfirmedAsync(booklet.Id);

        Assert.Single(await NotificationsAsync(beto, Granted));
        Assert.Empty(await NotificationsAsync(Carla, Granted));
    }

    [Theory]
    [InlineData(AdultsCoordinator)]
    [InlineData("DISTRICT_SECRETARY")]
    [InlineData("DISTRICT_DIRECTOR")]
    [InlineData("ADMIN")]
    [InlineData("SCOUT_LEADER")]
    public async Task Scenario4_OtherRolesCanNeitherListNorConfirm(string role)
    {
        var id = Assert.Single(await PendingOfOthersAsync(1));
        Authenticate(Eva, role, GrantingUser);

        using var list = await client.GetAsync(Pending);
        using var confirm = await PostDecisionsAsync((id, "CONFIRM"));

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, confirm.StatusCode);
        Assert.Equal([id], await PendingIdsAsync());
    }

    [Fact]
    public async Task AnonymousIsUnauthorized()
    {
        client.DefaultRequestHeaders.Authorization = null;
        using var list = await client.GetAsync(Pending);
        using var confirm = await PostDecisionsAsync((1, "CONFIRM"));
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, confirm.StatusCode);
    }

    [Fact]
    public async Task AnInvalidDecisionRejectsTheWholeBatch()
    {
        var ids = await PendingOfOthersAsync(2);
        var inProgress = Assert.Single(await LoadAsync(Hugo, 1));

        using (var empty = await DecideAsync())
            await AssertProblemAsync(empty, HttpStatusCode.BadRequest, null);
        using (var missing = await client.PostAsJsonAsync(Confirmations, new { }))
            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using (
            var hollow = await client.PostAsJsonAsync(
                Confirmations,
                new { decisions = new object?[] { null } }
            )
        )
            Assert.Equal(HttpStatusCode.BadRequest, hollow.StatusCode);
        using (var repeated = await DecideAsync((ids[0], "CONFIRM"), (ids[0], "NOT_YET")))
            await AssertProblemAsync(repeated, HttpStatusCode.BadRequest, null);
        using (var unknownCode = await DecideAsync((ids[0], "CONFIRM"), (ids[1], "MAYBE")))
            await AssertProblemAsync(unknownCode, HttpStatusCode.BadRequest, null);
        using (var unknown = await DecideAsync((ids[0], "CONFIRM"), (99999, "CONFIRM")))
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "urn:dsc:booklet:not-found");
        foreach (var decision in new[] { "CONFIRM", "NOT_YET" })
            using (var notPending = await DecideAsync((ids[0], "CONFIRM"), (inProgress, decision)))
                await AssertProblemAsync(notPending, HttpStatusCode.Conflict, NotPending);

        await AssertNothingConfirmedAsync(ids);
    }

    [Fact]
    public async Task AFailureHalfwayLeavesNothingDone()
    {
        var ids = await PendingOfOthersAsync(2);
        await db.Database.ExecuteSqlRawAsync(
            $"""
            CREATE FUNCTION fail_notification() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'fallo provocado'; END $$;
            CREATE TRIGGER fail_notification BEFORE INSERT ON notification
                FOR EACH ROW WHEN (NEW.recipient_person_id = {ids[
                1
            ]}) EXECUTE FUNCTION fail_notification();
            """
        );

        using var response = await DecideAsync((ids[0], "CONFIRM"), (ids[1], "CONFIRM"));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertNothingConfirmedAsync(ids);
        Assert.Empty(await NotificationsAsync(ids[0], Granted));
    }

    [Fact]
    public async Task OfTwoSimultaneousConfirmationsInOppositeOrderOnlyOneSucceeds()
    {
        var ids = await PendingOfOthersAsync(2);
        AsManager();

        var responses = await CompeteForBookletAsync(
            ids[0],
            () => PostDecisionsAsync((ids[0], "CONFIRM"), (ids[1], "CONFIRM")),
            () => PostDecisionsAsync((ids[1], "CONFIRM"), (ids[0], "CONFIRM"))
        );

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        await AssertProblemAsync(
            Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK),
            HttpStatusCode.Conflict,
            NotPending
        );
        foreach (var id in ids)
        {
            Assert.Single((await HistoryAsync(id)).Levels);
            Assert.Single(await NotificationsAsync(id, Granted));
        }
    }

    [Fact]
    public async Task ALevelAlreadyCurrentIsKeptWithItsOriginAndTheUsesAreRecordedOnIt()
    {
        await ApproveAsync(Recent, Tierra, Equipos);
        var booklet = await ApprovedThirdAsync(Tierra, Equipos);
        // Tierra ya figura como usada en ese mismo nivel.
        await UseInLevelAsync(Tierra, "IM I-II");

        await ConfirmedAsync(booklet.Id);

        var history = await HistoryAsync(ana);
        var level = Assert.Single(history.Levels);
        Assert.Equal(("2024-03-01", "MANUAL_REGISTRATION"), (level.GrantedOn, level.Origin));
        Assert.All(
            history.Modules,
            m => Assert.Equal([new UseItem("IM I-II", "2027-03-06")], m.UsedInLevels)
        );
        Assert.Equal(
            2,
            await ScalarAsync(
                $"SELECT count(*) AS \"Value\" FROM voluntary_module_use u JOIN level_confirmation c ON c.submission_id = u.submission_id WHERE c.booklet_id = {booklet.Id}"
            )
        );
        AsManager();
        var closed = await GetAsync<ClosedBooklet>($"{Booklets}/{booklet.Id}");
        Assert.Equal(Eva, closed.Closure!.ClosedBy.PersonId);
        Assert.Single(await NotificationsAsync(ana, Granted));
    }

    [Fact]
    public async Task EachConfirmationKeepsItsSubmissionAndGrantAfterAWithdrawalAndANewGrant()
    {
        await ApproveAsync(Recent, Legal, Tierra);
        var first = await ApprovedThirdAsync(Legal, Tierra);
        // El nivel manual vigente respalda la primera confirmación.
        await GrantAsync(ana, "IM I-II");
        await ConfirmedAsync(first.Id);
        await WithdrawLevelsAsync();

        var second = await AnotherReadyForThirdAsync();
        Assert.Equal("IM I-II", second.LevelCode);
        await AssertPresentableAsync(second.Id, Legal, Tierra);
        // Sin voluntarios también queda la confirmación.
        await ReviewedAsync(await ThirdAsync(second.Id, 1, Legal), "APPROVED");
        await ConfirmedAsync(second.Id);

        var confirmations = await db
            .LevelConfirmations.AsNoTracking()
            .Include(c => c.GrantedLevel)
            .Include(c => c.Submission)
            .Include(c => c.VoluntaryUses)
            .OrderBy(c => c.BookletId)
            .ToListAsync();
        Assert.Equal([first.Id, second.Id], confirmations.Select(c => c.BookletId));
        Assert.All(
            confirmations,
            c => Assert.Equal((c.BookletId, 3), (c.Submission.BookletId, c.Submission.Number))
        );
        Assert.Equal(
            [("ManualRegistration", false), ("LevelConfirmation", true)],
            confirmations.Select(c => (c.GrantedLevel.Origin.ToString(), c.GrantedLevel.IsCurrent))
        );
        Assert.Equal([Tierra], confirmations[0].VoluntaryUses.Select(u => u.TrainingModuleId));
        Assert.Empty(confirmations[1].VoluntaryUses);
        var modules = (await HistoryAsync(ana)).Modules.ToDictionary(m => m.ModuleId);
        Assert.Equal(["IM I-II"], modules[Legal].UsedInLevels.Select(use => use.LevelCode));
        Assert.Empty(modules[Tierra].UsedInLevels);
    }

    private Task WithdrawLevelsAsync() =>
        db.Database.ExecuteSqlAsync(
            $"""
            UPDATE scout_leader_training_level
            SET withdrawn_at = now(), withdrawn_by_user_id = {GrantingUser}, withdrawal_reason = 'Error'
            WHERE person_id = {ana} AND withdrawn_at IS NULL
            """
        );

    private void AsManager() => Authenticate(Eva, TrainingManager, GrantingUser);

    private Task<HttpResponseMessage> DecideAsync(params (long Id, string Decision)[] decisions)
    {
        AsManager();
        return PostDecisionsAsync(decisions);
    }

    private Task<HttpResponseMessage> PostDecisionsAsync(
        params (long Id, string Decision)[] decisions
    ) =>
        client.PostAsJsonAsync(
            Confirmations,
            new
            {
                decisions = decisions.Select(d => new { bookletId = d.Id, decision = d.Decision }),
            }
        );

    private async Task ConfirmedAsync(long bookletId)
    {
        using var response = await DecideAsync((bookletId, "CONFIRM"));
        var result = await ReadAsync<Result>(response, HttpStatusCode.OK);
        Assert.Equal([bookletId], result.ConfirmedBookletIds);
    }

    private async Task<long[]> PendingIdsAsync()
    {
        AsManager();
        return [.. (await GetAsync<PendingItem[]>(Pending)).Select(p => p.BookletId).Order()];
    }

    private async Task<History> HistoryAsync(long personId)
    {
        Authenticate(personId);
        return await GetAsync<History>("/api/v1/me/training-history");
    }

    /// <summary>Comprueba todas las apariciones de un módulo en el historial de Ana.</summary>
    private async Task AssertHistoryAsync(
        long moduleId,
        int appearances,
        bool presentable,
        string? reservedFor = null,
        string? usedIn = null
    )
    {
        var entries = (await HistoryAsync(ana)).Modules.Where(m => m.ModuleId == moduleId);
        Assert.Equal(
            Enumerable.Repeat((presentable, reservedFor, usedIn), appearances),
            entries.Select(m =>
                (
                    m.PresentableToday,
                    m.ReservedForLevelCode,
                    m.UsedInLevels.SingleOrDefault()?.LevelCode
                )
            )
        );
    }

    private async Task AssertNothingConfirmedAsync(long[] bookletIds)
    {
        Assert.Equal(bookletIds, await PendingIdsAsync());
        foreach (var id in bookletIds)
            Assert.Empty((await HistoryAsync(id)).Levels);
    }

    /// <summary>Ana se inscribe en el módulo y falta a su única sesión.</summary>
    private async Task FailAsync(long moduleId)
    {
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO training_module_session_status (id, code, name) VALUES (91, 'PLANNED', 'Planificada');
            INSERT INTO enrollment_source (id, code, name) VALUES (91, 'TEST', 'Prueba');
            INSERT INTO training_module_session (id, training_module_id, training_module_session_status_id)
                VALUES (930, {moduleId}, 91);
            INSERT INTO training_module_schedule
                (id, training_module_session_id, part_number, session_date, start_time, end_time, modality, status)
                VALUES (931, 930, 1, DATE '2027-02-20', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED');
            INSERT INTO training_module_enrollment
                (id, training_module_session_id, person_id, enrollment_source_id, formation_condition, had_account)
                VALUES (941, 930, {ana}, 91, 'LEADER', true);
            """
        );
        Authenticate(Eva, "DISTRICT_SECRETARY", GrantingUser);
        using var response = await client.PostAsJsonAsync(
            "/api/v1/sessions/931/attendance-list",
            new { entries = new[] { new { enrollmentId = 941, present = false } } }
        );
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>Cuadernillos de otros dirigentes, sin asesor vigente, con el tercer envío de Beto aprobado.</summary>
    private async Task<long[]> PendingOfOthersAsync(int count)
    {
        var ids = await LoadAsync(Hugo, count, "THIRD_SUBMISSION_APPROVED");
        await db.Database.ExecuteSqlAsync(
            $"""
            WITH third AS (
                INSERT INTO submission (booklet_id, number, version, status, submitted_at, submitted_by_person_id)
                SELECT id, 3, 1, 'APPROVED', now(), {beto} FROM unnest({ids}) AS id
                RETURNING id
            ), review AS (
                INSERT INTO submission_review (submission_id, reviewer_person_id, finished_at)
                SELECT id, {Hugo}, now() FROM third
            )
            INSERT INTO submission_module_check (submission_id, as_of) SELECT id, DATE '2027-03-01' FROM third
            """
        );
        return ids;
    }
}
