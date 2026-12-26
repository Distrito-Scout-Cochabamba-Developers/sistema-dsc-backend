using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 2")]
public class ProgrammingEditHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    private const string EditUrl = "/api/v1/admin/sessions/900";
    private const string EnrollUrl = "/api/v1/calendar/sessions/900/enrollments";
    private const long SmallPlace = 960;
    private const long LargePlace = 961;
    private const long InactivePlace = 962;

    [Fact]
    public async Task CapacityCountsTheEnrolledBeforeReleasingTheNewSpeaker()
    {
        Authenticate(Sara);
        var before = await SnapshotAsync();

        using var rejected = await EditAsync(SpeakerIs(Ana), capacity: 2);

        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Equal(before, await SnapshotAsync());

        using var assigned = await EditAsync(SpeakerIs(Ana));
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        using var reduced = await EditAsync(SpeakerIs(Ana), capacity: 2);
        Assert.Equal(HttpStatusCode.OK, reduced.StatusCode);
        Assert.Equal([BetoEnrollment, LuisEnrollment], await EnrollmentIdsAsync());
    }

    [Fact]
    public async Task SpeakerOfSeveralSessionsIsReleasedOnceAndRepeatingTheEditReleasesNobody()
    {
        Authenticate(Sara);
        var blocks = Blocks();
        blocks[1]["instructor"] = Internal(Ana);
        blocks[2]["instructor"] = Internal(Ana);

        using var first = await EditAsync(blocks);
        using var again = await EditAsync(blocks);

        var released = (await first.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!;
        Assert.Single(released.CancelledEnrollments!);
        Assert.Equal(2, released.EnrolledCount);
        var repeated = (await again.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!;
        Assert.Empty(repeated.CancelledEnrollments!);
        Assert.Equal([BetoEnrollment, LuisEnrollment], await EnrollmentIdsAsync());
    }

    [Fact]
    public async Task OmittedCapacityIsKeptAndExplicitNullRemovesTheLimit()
    {
        Authenticate(Sara);
        using var limited = await EditAsync(Blocks(), capacity: 5);
        using var omitted = await EditAsync(Blocks());
        Assert.Equal(
            5,
            (await omitted.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!.Capacity
        );

        using var unlimited = await EditAsync(Blocks(), capacity: null, sendCapacity: true);

        Assert.Equal(HttpStatusCode.OK, unlimited.StatusCode);
        Assert.Null((await unlimited.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!.Capacity);
    }

    [Fact]
    public async Task SmallestPlaceLimitsTheCapacityOnlyWhenCapacityOrPlacesChange()
    {
        await SeedPlacesAsync();
        Authenticate(Sara);
        var blocks = Blocks();
        blocks[1]["facilityId"] = LargePlace;
        blocks[2]["facilityId"] = SmallPlace;

        using var above = await EditAsync(blocks, capacity: 11);
        Assert.Equal(HttpStatusCode.BadRequest, above.StatusCode);
        using var unlimited = await EditAsync(blocks, capacity: null, sendCapacity: true);
        Assert.Equal(HttpStatusCode.BadRequest, unlimited.StatusCode);
        using var fits = await EditAsync(blocks, capacity: 10);
        Assert.Equal(HttpStatusCode.OK, fits.StatusCode);

        await db.Database.ExecuteSqlRawAsync("UPDATE facility SET capacity = 4 WHERE id = 960");
        blocks[2]["partTitle"] = "Título corregido";
        using var titled = await EditAsync(blocks);
        Assert.Equal(HttpStatusCode.OK, titled.StatusCode);
        using var changed = await EditAsync(blocks, capacity: 9);
        Assert.Equal(HttpStatusCode.BadRequest, changed.StatusCode);
    }

    [Fact]
    public async Task PastSessionCanKeepItsScheduleWhileAnotherIsPending()
    {
        Authenticate(Sara);
        var blocks = Blocks();
        blocks[0]["partTitle"] = "Título corregido";

        using var response = await EditAsync(blocks);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var edited = await db
            .TrainingModuleSchedules.AsNoTracking()
            .SingleAsync(x => x.Id == PastSchedule);
        Assert.Equal("Título corregido", edited.PartTitle);
        Assert.Equal(new DateOnly(2026, 11, 26), edited.SessionDate);
    }

    [Theory]
    [InlineData("12:00", HttpStatusCode.OK)]
    [InlineData("11:59", HttpStatusCode.BadRequest)]
    public async Task RescheduledSessionCannotStartInThePast(string start, HttpStatusCode expected)
    {
        Authenticate(Sara);
        var blocks = Blocks();
        blocks[2]["sessionDate"] = "2026-12-03";
        blocks[2]["startTime"] = start;
        blocks[2]["endTime"] = "13:00";

        using var response = await EditAsync(blocks);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(-1, HttpStatusCode.OK)]
    [InlineData(0, HttpStatusCode.BadRequest)]
    public async Task LastSessionMustEndInTheFuture(int seconds, HttpStatusCode expected)
    {
        clock.UtcNow = Now.AddSeconds(seconds);
        Authenticate(Sara);

        using var response = await EditAsync(Blocks()[..2]);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task BlocksWithoutIdKeepTheMatchingSessionsAndCancelledOnesSurviveOmission()
    {
        await CancelScheduleAsync(FutureSchedule);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET end_time = '13:00' WHERE id = 902"
        );
        Authenticate(Sara);
        var blocks = Blocks()[..2];
        blocks[1]["endTime"] = "13:00";
        foreach (var block in blocks)
            block.Remove("id");

        using var response = await EditAsync(blocks);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            [PastSchedule, TodaySchedule, FutureSchedule],
            await db
                .TrainingModuleSchedules.Where(x => x.TrainingModuleSessionId == Programming)
                .Select(x => x.Id)
                .Order()
                .ToListAsync()
        );
    }

    [Theory]
    [InlineData("foreign", HttpStatusCode.BadRequest)]
    [InlineData("repeated", HttpStatusCode.BadRequest)]
    [InlineData("cancelled", HttpStatusCode.Conflict)]
    public async Task InvalidSessionIdentityIsRejectedWithoutEffects(
        string problem,
        HttpStatusCode expected
    )
    {
        if (problem == "cancelled")
            await CancelScheduleAsync(FutureSchedule);
        Authenticate(Sara);
        var before = await SnapshotAsync();
        var blocks = Blocks();
        blocks[0]["partTitle"] = "No debe guardarse";
        if (problem != "cancelled")
            blocks[2]["id"] = problem == "foreign" ? CancelledSchedule : TodaySchedule;

        using var response = await EditAsync(blocks);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(before, await SnapshotAsync());
    }

    /// <summary>Con dos problemas a la vez, la respuesta es la del que se evalúa primero.</summary>
    [Theory]
    [InlineData("cancelledId", "laterHours", HttpStatusCode.Conflict)]
    [InlineData("earlierHours", "cancelledId", HttpStatusCode.BadRequest)]
    [InlineData("unknownPlace", "capacityBelowEnrolled", HttpStatusCode.NotFound)]
    [InlineData("inactivePlace", "unknownSpeaker", HttpStatusCode.BadRequest)]
    [InlineData("capacityAbovePlace", "unknownSpeaker", HttpStatusCode.BadRequest)]
    [InlineData("unknownSpeaker", "structureWithAttendance", HttpStatusCode.BadRequest)]
    [InlineData("structureWithAttendance", "negativeCapacity", HttpStatusCode.Conflict)]
    [InlineData("negativeCapacity", "removeEvaluated", HttpStatusCode.BadRequest)]
    [InlineData("capacityBelowEnrolled", "removeEvaluated", HttpStatusCode.Conflict)]
    [InlineData("capacityBelowEnrolled", "enrolledSpeakerWithAttendance", HttpStatusCode.Conflict)]
    public async Task FirstProblemDecidesTheResponse(
        string first,
        string second,
        HttpStatusCode expected
    )
    {
        await SeedPlacesAsync();
        Authenticate(Sara);
        foreach (var problem in new[] { first, second })
            await PrepareAsync(problem);
        var before = await SnapshotAsync();

        using var alone = await EditWithAsync(first);
        using var both = await EditWithAsync(first, second);

        Assert.Equal(expected, alone.StatusCode);
        Assert.Equal(expected, both.StatusCode);
        Assert.Equal(await DetailAsync(alone), await DetailAsync(both));
        using var other = await EditWithAsync(second);
        Assert.NotEqual(await DetailAsync(other), await DetailAsync(both));
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task FailureWhileRemovingEnrollmentsRollsBackTheWholeEdit()
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO account_invitation (user_id, enrollment_id, status, attempts, created_at, updated_at)
                VALUES (805, 941, 'PENDING', 0, '2026-12-01T12:00:00Z', '2026-12-01T12:00:00Z');
            CREATE FUNCTION reject_release() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF EXISTS (SELECT 1 FROM account_invitation WHERE enrollment_id = OLD.id AND status = 'CLOSED')
                    AND EXISTS (SELECT 1 FROM training_module_schedule WHERE id = 903 AND session_date = '2026-12-12')
                THEN RAISE EXCEPTION 'rejected'; END IF;
                RETURN OLD;
            END $$;
            CREATE TRIGGER reject_release BEFORE DELETE ON training_module_enrollment
                FOR EACH ROW EXECUTE FUNCTION reject_release();
            """
        );
        Authenticate(Sara);
        var before = await SnapshotAsync();
        var blocks = SpeakerIs(Ana);
        blocks[2]["sessionDate"] = "2026-12-12";

        using var failed = await EditAsync(blocks, capacity: 7);

        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal(before, await SnapshotAsync());

        await db.Database.ExecuteSqlRawAsync(
            "DROP TRIGGER reject_release ON training_module_enrollment"
        );
        using var retried = await EditAsync(blocks, capacity: 7);
        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        var invitation = await db.AccountInvitations.AsNoTracking().SingleAsync();
        Assert.Equal(AccountInvitation.Closed, invitation.Status);
        Assert.Null(invitation.EnrollmentId);
    }

    [Fact]
    public async Task AssigningAnEnrolledSpeakerWaitsForAttendanceAndIsRejected()
    {
        Authenticate(Sara);
        await using var transaction = await LockProgrammingAsync();
        var pending = EditAsync(SpeakerIs(Ana));
        await db.AssertBlockedByAsync(db);
        await InsertAttendanceAsync();
        await transaction.CommitAsync();

        using var response = await pending;

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains(AnaEnrollment, await EnrollmentIdsAsync());
        Assert.False(await TeachesAsync(Ana));
    }

    [Fact]
    public async Task AttendanceWaitsForTheEditAndRejectsTheReleasedEnrollment()
    {
        Authenticate(Sara);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await AssignSpeakerAsync(Ana);

        var pending = RecordAsync(TodaySchedule, AllOf(true, true, true));
        await db.AssertBlockedByAsync(db);
        await transaction.CommitAsync();

        using var stale = await pending;
        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        using var current = await RecordAsync(
            TodaySchedule,
            Entries((BetoEnrollment, true), (LuisEnrollment, true))
        );
        Assert.Equal(HttpStatusCode.Created, current.StatusCode);
    }

    [Fact]
    public async Task EditWaitsForSelfEnrollmentAndReleasesIt()
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await new EnrollParticipantInSessionCommandHandler(
            new TrainingModuleSessionRepository(db, clock),
            new UnitOfWork(db)
        ).HandleAsync(new(Programming, Carla.PersonId, "AUTHENTICATED_USER", "Usuario", null));
        Authenticate(Sara);

        var pending = EditAsync(SpeakerIs(Carla));
        await db.AssertBlockedByAsync(db);
        await transaction.CommitAsync();

        using var response = await pending;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var edited = (await response.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!;
        Assert.Single(edited.CancelledEnrollments!);
        Assert.True(await TeachesAsync(Carla));
        Assert.False(await IsEnrolledAsync(Carla));
    }

    [Fact]
    public async Task SelfEnrollmentWaitsForTheEditAndIsRejected()
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await AssignSpeakerAsync(Carla);
        Authenticate(Carla);

        var pending = client.PostAsync(EnrollUrl, null);
        await db.AssertBlockedByAsync(db);
        await transaction.CommitAsync();

        using var response = await pending;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(await TeachesAsync(Carla));
        Assert.False(await IsEnrolledAsync(Carla));
    }

    private static object Internal(Actor actor) => new { type = "INTERNAL", userId = actor.UserId };

    private static Dictionary<string, object?>[] Blocks() =>
        [
            Block(PastSchedule, 1, "2026-11-26", Olga),
            Block(TodaySchedule, 2, "2026-12-03", Diego),
            Block(FutureSchedule, 3, "2026-12-10", Diego),
        ];

    private static Dictionary<string, object?> Block(
        long id,
        int part,
        string date,
        Actor speaker
    ) =>
        new()
        {
            ["id"] = id,
            ["partNumber"] = part,
            ["sessionDate"] = date,
            ["startTime"] = "09:00",
            ["endTime"] = "12:00",
            ["modality"] = "IN_PERSON",
            ["instructor"] = Internal(speaker),
        };

    private static Dictionary<string, object?>[] SpeakerIs(Actor speaker)
    {
        var blocks = Blocks();
        blocks[2]["instructor"] = Internal(speaker);
        return blocks;
    }

    private Task<HttpResponseMessage> EditAsync(
        Dictionary<string, object?>[] schedules,
        int? capacity = null,
        bool sendCapacity = false
    )
    {
        var body = new Dictionary<string, object?> { ["schedules"] = schedules };
        if (sendCapacity || capacity is not null)
            body["capacity"] = capacity;
        return client.PutAsJsonAsync(EditUrl, body);
    }

    private async Task PrepareAsync(string problem)
    {
        switch (problem)
        {
            case "cancelledId":
                await CancelScheduleAsync(TodaySchedule);
                break;
            case "structureWithAttendance" or "enrolledSpeakerWithAttendance":
                await InsertAttendanceAsync();
                break;
            case "removeEvaluated":
                db.TrainingModuleEvaluations.Add(
                    new TrainingModuleEvaluation
                    {
                        TrainingModuleInstructorId = await db
                            .TrainingModuleInstructors.Where(x =>
                                x.TrainingModuleScheduleId == PastSchedule
                            )
                            .Select(x => x.Id)
                            .SingleAsync(),
                        EvaluatorType = new EvaluatorType { Code = "PRUEBA", Name = "Prueba" },
                        TrainingModuleEnrollmentId = AnaEnrollment,
                        EvaluatorPersonId = Ana.PersonId,
                    }
                );
                await db.SaveChangesAsync();
                break;
        }
    }

    private Task<HttpResponseMessage> EditWithAsync(params string[] problems)
    {
        var blocks = Blocks().ToList();
        var past = blocks[0];
        var today = blocks[1];
        var future = blocks[2];
        if (problems.Contains("earlierHours"))
            blocks = [future];
        if (problems.Contains("laterHours"))
            blocks = [past, future];
        int? capacity = null;
        foreach (var problem in problems)
            switch (problem)
            {
                case "cancelledId" when problems.Contains("earlierHours"):
                    blocks = [future, today];
                    break;
                case "cancelledId":
                    blocks = [today, future];
                    break;
                case "earlierHours" or "laterHours":
                    future["endTime"] = "08:00";
                    break;
                case "unknownPlace":
                    today["facilityId"] = 999999;
                    break;
                case "inactivePlace":
                    today["facilityId"] = InactivePlace;
                    break;
                case "capacityAbovePlace":
                    today["facilityId"] = SmallPlace;
                    capacity = 11;
                    break;
                case "capacityBelowEnrolled":
                    capacity = 2;
                    break;
                case "negativeCapacity":
                    capacity = -1;
                    break;
                case "unknownSpeaker":
                    today["instructor"] = new { type = "INTERNAL", userId = 999999 };
                    break;
                case "enrolledSpeakerWithAttendance":
                    future["instructor"] = Internal(Ana);
                    break;
                case "structureWithAttendance":
                    future["sessionDate"] = "2026-12-11";
                    break;
                case "removeEvaluated":
                    blocks.Remove(past);
                    break;
            }
        return EditAsync([.. blocks], capacity);
    }

    private static async Task<string?> DetailAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.TryGetProperty("detail", out var detail)
            ? detail.GetString()
            : null;
    }

    private Task SeedPlacesAsync()
    {
        db.Facilities.AddRange(
            new Facility
            {
                Id = SmallPlace,
                Name = "Lugar pequeño",
                Capacity = 10,
                IsActive = true,
            },
            new Facility
            {
                Id = LargePlace,
                Name = "Lugar grande",
                Capacity = 40,
                IsActive = true,
            },
            new Facility
            {
                Id = InactivePlace,
                Name = "Lugar desactivado",
                IsActive = false,
            }
        );
        return db.SaveChangesAsync();
    }

    private Task CancelScheduleAsync(long id) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE training_module_schedule SET status = 'CANCELLED', cancelled_at = '2026-12-03T15:00:00Z', cancelled_by_user_id = 803 WHERE id = {id}"
        );

    private Task InsertAttendanceAsync() =>
        db.Database.ExecuteSqlRawAsync(
            "INSERT INTO attendance_list (training_module_schedule_id, training_module_session_id, recorded_by_user_id, recorded_at) VALUES (901, 900, 803, '2026-12-03T16:00:00Z')"
        );

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> LockProgrammingAsync()
    {
        var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM training_module_session WHERE id = 900 FOR UPDATE"
        );
        return transaction;
    }

    private Task AssignSpeakerAsync(Actor speaker)
    {
        WriteTrainingModuleScheduleDto Schedule(long id, short part, DateOnly date, Actor actor) =>
            new(
                date,
                new TimeOnly(9, 0),
                new TimeOnly(12, 0),
                PartNumber: part,
                Instructor: new("INTERNAL", actor.UserId),
                Id: id,
                Modality: "IN_PERSON"
            );
        return new UpdateTrainingModuleSessionCommandHandler(
            new TrainingModuleSessionRepository(db, clock),
            clock,
            new UnitOfWork(db)
        ).HandleAsync(
            new(
                Programming,
                new([
                    Schedule(PastSchedule, 1, new(2026, 11, 26), Olga),
                    Schedule(TodaySchedule, 2, new(2026, 12, 3), Diego),
                    Schedule(FutureSchedule, 3, new(2026, 12, 10), speaker),
                ])
            )
        );
    }

    private Task<List<long>> EnrollmentIdsAsync() =>
        db
            .TrainingModuleEnrollments.Where(x => x.TrainingModuleSessionId == Programming)
            .Select(x => x.Id)
            .Order()
            .ToListAsync();

    private Task<bool> IsEnrolledAsync(Actor actor) =>
        db.TrainingModuleEnrollments.AnyAsync(x =>
            x.TrainingModuleSessionId == Programming && x.PersonId == actor.PersonId
        );

    private Task<bool> TeachesAsync(Actor actor) =>
        db.TrainingModuleInstructors.AnyAsync(x =>
            x.Schedule.TrainingModuleSessionId == Programming && x.PersonId == actor.PersonId
        );

    private async Task<string> SnapshotAsync()
    {
        await using var scope = app.Services.CreateAsyncScope();
        var fresh = scope.ServiceProvider.GetRequiredService<ScoutDbContext>();
        return await fresh
            .Database.SqlQueryRaw<string>(
                """
                SELECT jsonb_build_object(
                    'programming', (SELECT jsonb_agg(to_jsonb(s) ORDER BY s.id) FROM training_module_session s),
                    'schedules', (SELECT jsonb_agg(to_jsonb(b) ORDER BY b.id) FROM training_module_schedule b),
                    'speakers', (SELECT jsonb_agg(to_jsonb(i) ORDER BY i.id) FROM training_module_instructor i),
                    'enrollments', (SELECT jsonb_agg(to_jsonb(e) ORDER BY e.id) FROM training_module_enrollment e),
                    'invitations', (SELECT jsonb_agg(to_jsonb(a) ORDER BY a.id) FROM account_invitation a)
                )::text AS "Value"
                """
            )
            .SingleAsync();
    }
}
