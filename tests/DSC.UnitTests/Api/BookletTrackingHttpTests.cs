using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>#309 / Historia 6.3: panel de seguimiento de cuadernillos con filtros y alertas.</summary>
[Collection("Training requirements PostgreSQL 5")]
public class BookletTrackingHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    private const string Tracking = "/api/v1/booklets/tracking";
    private const long Manager = 941;
    private const long Coordinator = 942;
    private const long Secretary = 943;
    private const long Admin = 944;

    private sealed record TrackingCurrentSubmissionItem(
        long Id,
        int Number,
        int Version,
        string Status,
        DateTime SubmittedAt,
        int DaysSinceSubmission
    );

    private sealed record ScoutGroupItem(long Id, string Name);

    private sealed record TrackingItem(
        long Id,
        PersonItem Leader,
        string LevelCode,
        string LevelName,
        BranchItem? Branch,
        ScoutGroupItem? ScoutGroup,
        PersonItem? Advisor,
        PersonItem? Reviewer,
        string Status,
        DateTime StartedAt,
        TrackingCurrentSubmissionItem? CurrentSubmission,
        KeyDatesItem? KeyDates,
        string[] Alerts
    );

    private sealed record TrackingOptionsItem(
        ScoutGroupItem[] ScoutGroups,
        PersonItem[] Advisors,
        PersonItem[] Reviewers
    );

    private sealed record BookletTrackingResponse(
        TrackingItem[] Items,
        TrackingOptionsItem Options
    );

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await RoleHolderAsync(Manager, TrainingManager);
        await RoleHolderAsync(Coordinator, AdultsCoordinator);
        await RoleHolderAsync(Secretary, "DISTRICT_SECRETARY");
        await RoleHolderAsync(Admin, "ADMIN");
    }

    [Fact]
    public async Task Overview_ShowsBookletsInAllStatesWithoutFirstSubmissionAndUnfilteredOptions()
    {
        await MemberAsync(Hugo, branchCode: "CUBS");
        await MemberAsync(Iris, branchCode: "ROVERS");

        // 1. AWAITING_ADVISOR sin primer envío (Ana, grupo Tunari, IM I-II).
        await SetBranchAsync("CUBS");
        var awaiting = await StartAsync(beto);

        // 2. IN_PROGRESS sin primer envío (Dora, grupo La Salle, IM I-II, asesor Beto).
        await SetPersonAffiliationAsync(Dora, OtherGroup, "ROVERS");
        var inProgressNoSubmission = await StartForAsync(Dora, beto);
        await ActAsync(beto, inProgressNoSubmission.Advisory!.Id, "accept");

        // 3. IN_PROGRESS con primer envío (nuevo dirigente, grupo La Salle, IM III, rama ROVERS, asesor Carla, revisor Iris).
        var leaderIm3 = await CreateLeaderAsync(
            2101,
            "Lina",
            OtherGroup,
            "ROVERS",
            grantIm12: true
        );
        var im3 = await StartForAsync(leaderIm3, Carla);
        await ActAsync(Carla, im3.Advisory!.Id, "accept");
        var im3First = await SubmitAsAsync(Carla, im3.Id, "ROVERS");

        // 4. THIRD_SUBMISSION_APPROVED (nuevo dirigente, grupo Tunari, IM I-II, rama SCOUTS, asesor Beto, sin revisor vigente).
        var leaderApproved3 = await CreateLeaderAsync(2102, "Mario", groupId, "SCOUTS");
        var thirdApproved = await StartForAsync(leaderApproved3, beto);
        await ActAsync(beto, thirdApproved.Advisory!.Id, "accept");
        await SubmitAsAsync(beto, thirdApproved.Id, "SCOUTS");
        await db.Database.ExecuteSqlAsync(
            $"UPDATE review_assignment SET status = 'REPLACED' WHERE booklet_id = {thirdApproved.Id}"
        );
        await SetBookletStatusAsync(thirdApproved.Id, "THIRD_SUBMISSION_APPROVED");

        // 5. LEVEL_CONFIRMED (cerrado, sin alertas aunque tenga revisión vieja).
        var leaderConfirmed = await CreateLeaderAsync(2103, "Nora", groupId, "CUBS");
        var confirmed = await StartForAsync(leaderConfirmed, beto);
        await ActAsync(beto, confirmed.Advisory!.Id, "accept");
        await SubmitAsAsync(beto, confirmed.Id, "CUBS");
        await SetBookletStatusAsync(confirmed.Id, "LEVEL_CONFIRMED");

        // 6. NOT_APPROVED (cerrado, sin alertas).
        var leaderNotApproved = await CreateLeaderAsync(2104, "Omar", OtherGroup, "VENTURERS");
        var notApproved = await StartForAsync(leaderNotApproved, Carla);
        await ActAsync(Carla, notApproved.Advisory!.Id, "accept");
        await SetBookletStatusAsync(notApproved.Id, "NOT_APPROVED");

        // Avanzamos 5 días en calendario de Bolivia (11/03/2027).
        now = new(2027, 3, 11, 15, 0, 0, TimeSpan.Zero);

        Authenticate(Manager, TrainingManager);
        var panel = await GetAsync<BookletTrackingResponse>(Tracking);

        Assert.Equal(6, panel.Items.Length);

        var awaitingItem = Assert.Single(panel.Items, x => x.Id == awaiting.Id);
        Assert.Equal("AWAITING_ADVISOR", awaitingItem.Status);
        Assert.Equal("IM I-II", awaitingItem.LevelCode);
        Assert.Equal("Insignia de Madera I-II", awaitingItem.LevelName);
        Assert.Null(awaitingItem.Branch);
        Assert.Equal(groupId, awaitingItem.ScoutGroup?.Id);
        Assert.Null(awaitingItem.Advisor);
        Assert.Null(awaitingItem.Reviewer);
        Assert.Null(awaitingItem.CurrentSubmission);
        Assert.Null(awaitingItem.KeyDates);
        Assert.Equal(["NO_ADVISOR"], awaitingItem.Alerts);

        var noSubItem = Assert.Single(panel.Items, x => x.Id == inProgressNoSubmission.Id);
        Assert.Equal("IN_PROGRESS", noSubItem.Status);
        Assert.Null(noSubItem.Branch);
        Assert.Equal(OtherGroup, noSubItem.ScoutGroup?.Id);
        Assert.Equal(beto, noSubItem.Advisor?.PersonId);
        Assert.Null(noSubItem.Reviewer);
        Assert.Null(noSubItem.CurrentSubmission);
        Assert.Null(noSubItem.KeyDates);
        Assert.Empty(noSubItem.Alerts);

        var im3Item = Assert.Single(panel.Items, x => x.Id == im3.Id);
        Assert.Equal("IN_PROGRESS", im3Item.Status);
        Assert.Equal("IM III", im3Item.LevelCode);
        Assert.Equal("ROVERS", im3Item.Branch?.Code);
        Assert.Equal(OtherGroup, im3Item.ScoutGroup?.Id);
        Assert.Equal(Carla, im3Item.Advisor?.PersonId);
        Assert.Equal(Iris, im3Item.Reviewer?.PersonId);
        Assert.NotNull(im3Item.CurrentSubmission);
        Assert.Equal(im3First.Id, im3Item.CurrentSubmission!.Id);
        Assert.Equal(1, im3Item.CurrentSubmission.Number);
        Assert.Equal(1, im3Item.CurrentSubmission.Version);
        Assert.Equal("UNDER_REVIEW", im3Item.CurrentSubmission.Status);
        Assert.Equal(5, im3Item.CurrentSubmission.DaysSinceSubmission);
        Assert.NotNull(im3Item.KeyDates);
        Assert.Empty(im3Item.Alerts);

        var thirdApprovedItem = Assert.Single(panel.Items, x => x.Id == thirdApproved.Id);
        Assert.Equal("THIRD_SUBMISSION_APPROVED", thirdApprovedItem.Status);
        Assert.Null(thirdApprovedItem.Reviewer);
        Assert.Empty(thirdApprovedItem.Alerts);

        var confirmedItem = Assert.Single(panel.Items, x => x.Id == confirmed.Id);
        Assert.Equal("LEVEL_CONFIRMED", confirmedItem.Status);
        Assert.Empty(confirmedItem.Alerts);

        var notApprovedItem = Assert.Single(panel.Items, x => x.Id == notApproved.Id);
        Assert.Equal("NOT_APPROVED", notApprovedItem.Status);
        Assert.Empty(notApprovedItem.Alerts);

        // Opciones disponibles desde todos los cuadernillos.
        Assert.Equal(
            new[] { OtherGroup, groupId }.Order(),
            panel.Options.ScoutGroups.Select(g => g.Id).Order()
        );
        Assert.Equal(
            new[] { beto, Carla }.Order(),
            panel.Options.Advisors.Select(a => a.PersonId).Order()
        );
        Assert.Equal(
            new[] { Hugo, Iris }.Order(),
            panel.Options.Reviewers.Select(r => r.PersonId).Order()
        );
    }

    [Fact]
    public async Task Alerts_FireAtExactDayBoundariesAndMatchContractRules()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();

        // Día 14 (02:00 UTC del 21 = 22:00 del 20/03 en Bolivia): sin REVIEW_OVERDUE.
        now = new(2027, 3, 21, 2, 0, 0, TimeSpan.Zero);
        Authenticate(Manager, TrainingManager);
        var day14 = Assert.Single((await GetAsync<BookletTrackingResponse>(Tracking)).Items);
        Assert.Equal(14, day14.CurrentSubmission!.DaysSinceSubmission);
        Assert.Empty(day14.Alerts);
        Assert.Empty(
            (await GetAsync<BookletTrackingResponse>($"{Tracking}?alert=REVIEW_OVERDUE")).Items
        );

        // Día 15 (04:00 UTC del 21 = 00:00 del 21/03 en Bolivia): REVIEW_OVERDUE.
        now = new(2027, 3, 21, 4, 0, 0, TimeSpan.Zero);
        var day15 = Assert.Single((await GetAsync<BookletTrackingResponse>(Tracking)).Items);
        Assert.Equal(15, day15.CurrentSubmission!.DaysSinceSubmission);
        Assert.Equal(["REVIEW_OVERDUE"], day15.Alerts);
        Assert.Single(
            (await GetAsync<BookletTrackingResponse>($"{Tracking}?alert=REVIEW_OVERDUE")).Items,
            x => x.Id == booklet.Id
        );

        // Tras revisar el envío, REVIEW_OVERDUE desaparece.
        await ReviewedAsync(first);
        Authenticate(Manager, TrainingManager);
        var reviewed = Assert.Single((await GetAsync<BookletTrackingResponse>(Tracking)).Items);
        Assert.Empty(reviewed.Alerts);

        // KEY_DATE_OVERDUE en el límite del 2do envío (08/05/2027 vs 09/05/2027).
        now = new(2027, 5, 8, 18, 0, 0, TimeSpan.Zero);
        var onDueDate = Assert.Single((await GetAsync<BookletTrackingResponse>(Tracking)).Items);
        Assert.Equal("DUE_SOON", onDueDate.KeyDates!.SecondSubmission.Status);
        Assert.Empty(onDueDate.Alerts);

        now = new(2027, 5, 9, 10, 0, 0, TimeSpan.Zero);
        var afterDueDate = Assert.Single((await GetAsync<BookletTrackingResponse>(Tracking)).Items);
        Assert.Equal("OVERDUE", afterDueDate.KeyDates!.SecondSubmission.Status);
        Assert.Equal(["KEY_DATE_OVERDUE"], afterDueDate.Alerts);
        Assert.Single(
            (await GetAsync<BookletTrackingResponse>($"{Tracking}?alert=KEY_DATE_OVERDUE")).Items,
            x => x.Id == booklet.Id
        );

        // Al hacer el 2do envío tarde, pasa a MET y se apaga KEY_DATE_OVERDUE.
        await SubmittedAsync(booklet.Id, number: 2);
        Authenticate(Manager, TrainingManager);
        var afterLateSecond = Assert.Single(
            (await GetAsync<BookletTrackingResponse>(Tracking)).Items
        );
        Assert.Equal("MET", afterLateSecond.KeyDates!.SecondSubmission.Status);
        Assert.True(afterLateSecond.KeyDates.SecondSubmission.Overdue);
        Assert.Empty(afterLateSecond.Alerts);

        // NO_REVIEWER al quedar sin asignación vigente.
        await db.Database.ExecuteSqlAsync(
            $"UPDATE review_assignment SET status = 'REPLACED' WHERE booklet_id = {booklet.Id}"
        );
        var withoutReviewer = Assert.Single(
            (await GetAsync<BookletTrackingResponse>($"{Tracking}?alert=NO_REVIEWER")).Items
        );
        Assert.Equal(["NO_REVIEWER"], withoutReviewer.Alerts);

        // En THIRD_SUBMISSION_APPROVED sin asesor aceptado: NO_ADVISOR sí, NO_REVIEWER no (ajuste R0 #9).
        await SetBookletStatusAsync(booklet.Id, "THIRD_SUBMISSION_APPROVED");
        await db.Database.ExecuteSqlAsync(
            $"UPDATE advisory SET status = 'TERMINATED' WHERE booklet_id = {booklet.Id}"
        );
        var thirdWithoutAdvisor = Assert.Single(
            (await GetAsync<BookletTrackingResponse>($"{Tracking}?alert=NO_ADVISOR")).Items
        );
        Assert.Equal(["NO_ADVISOR"], thirdWithoutAdvisor.Alerts);
        Assert.Empty(
            (await GetAsync<BookletTrackingResponse>($"{Tracking}?alert=NO_REVIEWER")).Items
        );

        // Al cerrar el cuadernillo desaparecen todas las alertas.
        await SetBookletStatusAsync(booklet.Id, "NOT_APPROVED");
        var closed = Assert.Single((await GetAsync<BookletTrackingResponse>(Tracking)).Items);
        Assert.Empty(closed.Alerts);
        Assert.Empty(
            (await GetAsync<BookletTrackingResponse>($"{Tracking}?alert=NO_ADVISOR")).Items
        );
    }

    [Fact]
    public async Task Filters_WorkIndividuallyAndCombinedWhileKeepingOptionsUnfiltered()
    {
        await MemberAsync(Hugo, branchCode: "CUBS");
        await MemberAsync(Iris, branchCode: "ROVERS");

        // A: Ana, Tunari, IM I-II, CUBS, asesor Beto, revisor Hugo, IN_PROGRESS, sin alertas el día 1.
        await SetBranchAsync("CUBS");
        var a = await StartAsync(beto);
        await ActAsync(beto, a.Advisory!.Id, "accept");
        await SubmitAsAsync(beto, a.Id, "CUBS");

        // B: Lina, La Salle, IM III, ROVERS, asesor Carla, revisor Iris, IN_PROGRESS.
        var lina = await CreateLeaderAsync(2201, "Lina", OtherGroup, "ROVERS", grantIm12: true);
        var b = await StartForAsync(lina, Carla);
        await ActAsync(Carla, b.Advisory!.Id, "accept");
        await SubmitAsAsync(Carla, b.Id, "ROVERS");

        // C: Mario, Tunari, IM I-II, sin primer envío, AWAITING_ADVISOR (NO_ADVISOR).
        var mario = await CreateLeaderAsync(2202, "Mario", groupId, "ROVERS");
        var c = await StartForAsync(mario, beto);

        Authenticate(Manager, TrainingManager);

        var byStatus = await GetAsync<BookletTrackingResponse>(
            $"{Tracking}?status=AWAITING_ADVISOR"
        );
        Assert.Equal([c.Id], byStatus.Items.Select(x => x.Id));
        Assert.Equal(2, byStatus.Options.ScoutGroups.Length);
        Assert.Equal(2, byStatus.Options.Advisors.Length);
        Assert.Equal(2, byStatus.Options.Reviewers.Length);

        var byLevel = await GetAsync<BookletTrackingResponse>($"{Tracking}?levelCode=IM%20III");
        Assert.Equal([b.Id], byLevel.Items.Select(x => x.Id));

        var byBranch = await GetAsync<BookletTrackingResponse>($"{Tracking}?branchCode=ROVERS");
        Assert.Equal([b.Id], byBranch.Items.Select(x => x.Id));

        var byGroup = await GetAsync<BookletTrackingResponse>(
            $"{Tracking}?scoutGroupId={OtherGroup}"
        );
        Assert.Equal([b.Id], byGroup.Items.Select(x => x.Id));

        var byAdvisor = await GetAsync<BookletTrackingResponse>(
            $"{Tracking}?advisorPersonId={Carla}"
        );
        Assert.Equal([b.Id], byAdvisor.Items.Select(x => x.Id));

        var byReviewer = await GetAsync<BookletTrackingResponse>(
            $"{Tracking}?reviewerPersonId={Hugo}"
        );
        Assert.Equal([a.Id], byReviewer.Items.Select(x => x.Id));

        var byAlert = await GetAsync<BookletTrackingResponse>($"{Tracking}?alert=NO_ADVISOR");
        Assert.Equal([c.Id], byAlert.Items.Select(x => x.Id));

        // Dos filtros combinados.
        var combinedMatch = await GetAsync<BookletTrackingResponse>(
            $"{Tracking}?status=IN_PROGRESS&branchCode=ROVERS"
        );
        Assert.Equal([b.Id], combinedMatch.Items.Select(x => x.Id));

        var combinedEmpty = await GetAsync<BookletTrackingResponse>(
            $"{Tracking}?scoutGroupId={groupId}&branchCode=ROVERS"
        );
        Assert.Empty(combinedEmpty.Items);
        Assert.Equal(2, combinedEmpty.Options.ScoutGroups.Length);
    }

    [Fact]
    public async Task UnknownFilterCode_ReturnsBadRequestProblemDetails()
    {
        Authenticate(Manager, TrainingManager);

        foreach (
            var query in new[]
            {
                "status=DESCONOCIDO",
                "levelCode=IM%20IV",
                "branchCode=INVALIDA",
                "alert=NO_EXISTE",
                "scoutGroupId=0",
                "advisorPersonId=-1",
                "reviewerPersonId=0",
            }
        )
        {
            using var response = await client.GetAsync($"{Tracking}?{query}");
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, type: null);
        }
    }

    [Fact]
    public async Task Authorization_AllowsSupervisionAndForbidsOtherRoles()
    {
        await UnderReviewByHugoAsync();

        // Sin autenticar -> 401.
        client.DefaultRequestHeaders.Authorization = null;
        using (var unauth = await client.GetAsync(Tracking))
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

        // Dirigente, asesor, revisor, Secretaría Distrital y ADMIN -> 403.
        foreach (
            var (personId, role) in new (long, string)[]
            {
                (ana, "SCOUT_LEADER"),
                (beto, "SCOUT_LEADER"),
                (Hugo, "SCOUT_LEADER"),
                (Secretary, "DISTRICT_SECRETARY"),
                (Admin, "ADMIN"),
            }
        )
        {
            Authenticate(personId, role);
            using var forbidden = await client.GetAsync(Tracking);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        // Responsable de Formación Distrital y Coordinador de Adultos en el Escultismo -> 200.
        Authenticate(Manager, TrainingManager);
        Assert.Single((await GetAsync<BookletTrackingResponse>(Tracking)).Items);

        Authenticate(Coordinator, AdultsCoordinator);
        Assert.Single((await GetAsync<BookletTrackingResponse>(Tracking)).Items);
    }

    private async Task<long> CreateLeaderAsync(
        long id,
        string firstName,
        long scoutGroupId,
        string branchCode,
        bool grantIm12 = false
    )
    {
        var card = $"93{id}";
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT {id}, {card}, {firstName}, 'Ficticia', id FROM person_status WHERE code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible) VALUES ({id}, false);
            """
        );
        await SetPersonAffiliationAsync(id, scoutGroupId, branchCode);
        if (grantIm12)
            await GrantAsync(id, "IM I-II");
        return id;
    }

    private Task SetPersonAffiliationAsync(long personId, long scoutGroupId, string branchCode) =>
        db.Database.ExecuteSqlAsync(
            $"""
            DELETE FROM scout_affiliation WHERE person_id = {personId};
            INSERT INTO scout_affiliation
                (person_id, scout_group_id, branch_id, scout_position_id, valid_from, valid_until, is_primary)
            SELECT {personId}, {scoutGroupId}, id, {leaderPositionId}, DATE '2024-01-01', NULL, true
            FROM branch WHERE code = {branchCode};
            """
        );

    private async Task<BookletItem> StartForAsync(long leaderPersonId, long advisorPersonId)
    {
        Authenticate(leaderPersonId);
        using var response = await client.PostAsJsonAsync(MyBooklets, new { advisorPersonId });
        return await ReadAsync<BookletItem>(response, HttpStatusCode.Created);
    }

    private async Task<SubmissionItem> SubmitAsAsync(
        long advisorPersonId,
        long bookletId,
        string branchCode
    )
    {
        Authenticate(advisorPersonId);
        using var response = await SubmitAsync(bookletId, branchCode, number: 1, version: 1);
        return await ReadAsync<SubmissionItem>(response, HttpStatusCode.Created);
    }
}
