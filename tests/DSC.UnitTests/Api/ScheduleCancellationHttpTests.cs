using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>Estado por sesión, disponibilidad de inscripción y condición histórica. Hoy es 03/12/2026.</summary>
[Collection("Training requirements PostgreSQL 4")]
public class ScheduleCancellationHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    private const long Programming = 900;

    private Task<HttpResponseMessage> CancelAsync(long scheduleId, string? reason = null) =>
        client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{Programming}/schedules/{scheduleId}/cancel",
            new { reason }
        );

    private async Task<Dictionary<long, bool>> ApprovalsAsync() =>
        await db
            .ModuleApprovals.AsNoTracking()
            .ToDictionaryAsync(x => x.TrainingModuleEnrollmentId, x => x.Approved);

    private async Task RecordedAsync(long scheduleId, object payload)
    {
        using var response = await RecordAsync(scheduleId, payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private Task MoveAsync(long scheduleId, string date) =>
        db.Database.ExecuteSqlAsync(
            $"UPDATE training_module_schedule SET session_date = {DateOnly.Parse(date)}, start_time = '12:00', end_time = '21:00' WHERE id = {scheduleId}"
        );

    [Fact]
    public async Task ApprovesWithTheTwoSessionsHeldWhenTheSecondIsCancelled()
    {
        await MoveAsync(FutureSchedule, "2026-12-03");
        Authenticate(Sara);
        using var cancelled = await CancelAsync(TodaySchedule, "  Lluvia  ");
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        using var json = JsonDocument.Parse(await cancelled.Content.ReadAsStringAsync());
        var schedules = json.RootElement.GetProperty("schedules").EnumerateArray().ToArray();
        Assert.Equal(
            ["SCHEDULED", "CANCELLED", "SCHEDULED"],
            schedules.Select(s => s.GetProperty("status").GetString())
        );
        Assert.Equal("Lluvia", schedules[1].GetProperty("cancellationReason").GetString());
        Assert.Equal("Sara Vidal", schedules[1].GetProperty("cancelledBy").GetString());

        await RecordedAsync(PastSchedule, AllOf(true, false, true));
        await RecordedAsync(FutureSchedule, AllOf(true, true, true));

        Assert.Equal(
            new Dictionary<long, bool>
            {
                [AnaEnrollment] = true,
                [BetoEnrollment] = false,
                [LuisEnrollment] = true,
            },
            await ApprovalsAsync()
        );
        using var rejected = await RecordAsync(TodaySchedule, AllOf(true, true, true));
        await AssertProblemAsync(
            rejected,
            HttpStatusCode.Conflict,
            "urn:dsc:attendance:session-cancelled"
        );
    }

    [Fact]
    public async Task CancellingTheLastSessionEvaluatesWithTheNewLastOne()
    {
        Authenticate(Sara);
        await RecordedAsync(PastSchedule, AllOf(true, true, true));
        await MoveAsync(TodaySchedule, "2026-12-03");
        await RecordedAsync(TodaySchedule, AllOf(true, false, true));
        Assert.Empty(await ApprovalsAsync());

        using var cancelled = await CancelAsync(FutureSchedule);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);

        var approvals = await ApprovalsAsync();
        Assert.True(approvals[AnaEnrollment]);
        Assert.False(approvals[BetoEnrollment]);
        Assert.Equal(
            new DateOnly(2026, 12, 3),
            (
                await db
                    .ModuleApprovals.AsNoTracking()
                    .SingleAsync(x => x.TrainingModuleEnrollmentId == AnaEnrollment)
            ).ApprovalDate
        );
    }

    [Fact]
    public async Task CancellingAPendingSessionReevaluatesWhenTheLastOneIsAlreadyRecorded()
    {
        await MoveAsync(FutureSchedule, "2026-12-03");
        Authenticate(Sara);
        await RecordedAsync(FutureSchedule, AllOf(true, true, false));
        await RecordedAsync(PastSchedule, AllOf(true, false, true));
        Assert.All(await ApprovalsAsync(), approval => Assert.False(approval.Value));

        using var cancelled = await CancelAsync(TodaySchedule);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);

        Assert.Equal(
            new Dictionary<long, bool>
            {
                [AnaEnrollment] = true,
                [BetoEnrollment] = false,
                [LuisEnrollment] = false,
            },
            await ApprovalsAsync()
        );
    }

    [Fact]
    public async Task ConcurrentCancellationOfTheLastSessionAndCorrectionKeepBothEffects()
    {
        Authenticate(Sara);
        await RecordedAsync(PastSchedule, AllOf(true, true, true));
        await MoveAsync(FutureSchedule, "2026-12-03");
        await RecordedAsync(TodaySchedule, AllOf(false, true, true));

        var responses = await Task.WhenAll(
            CancelAsync(FutureSchedule),
            client.PostAsJsonAsync(
                $"{ListPath(TodaySchedule)}/corrections",
                Entries((AnaEnrollment, true), (BetoEnrollment, false))
            )
        );

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(
            new Dictionary<long, bool>
            {
                [AnaEnrollment] = true,
                [BetoEnrollment] = false,
                [LuisEnrollment] = true,
            },
            await ApprovalsAsync()
        );
    }

    [Fact]
    public async Task AProgrammingWithRecordedAttendanceCannotBeCancelled()
    {
        await MoveAsync(FutureSchedule, "2026-12-03");
        Authenticate(Sara);
        foreach (var schedule in new[] { PastSchedule, TodaySchedule, FutureSchedule })
            await RecordedAsync(schedule, AllOf(true, true, true));

        using var rejected = await client.PostAsync(
            $"/api/v1/admin/sessions/{Programming}/cancel",
            null
        );

        await AssertProblemAsync(rejected, HttpStatusCode.Conflict, null);
        Assert.NotEqual("CANCELLED", (await CalendarItemAsync()).GetProperty("status").GetString());
        var approvals = await ApprovalsAsync();
        Assert.Equal(3, approvals.Count);
        Assert.All(approvals, approval => Assert.True(approval.Value));
    }

    [Fact]
    public async Task AProgrammingWithoutAttendanceCanBeCancelled()
    {
        Authenticate(Sara);
        using var cancelled = await client.PostAsync(
            $"/api/v1/admin/sessions/{Programming}/cancel",
            null
        );
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal("CANCELLED", (await CalendarItemAsync()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task OnlyOneOfAConcurrentCancellationAndAttendanceListSucceeds()
    {
        Authenticate(Sara);
        var responses = await Task.WhenAll(
            client.PostAsync($"/api/v1/admin/sessions/{Programming}/cancel", null),
            RecordAsync(TodaySchedule, AllOf(true, true, true))
        );

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var cancelled = responses[0].StatusCode == HttpStatusCode.OK;
        Assert.Equal(!cancelled, (await GetListAsync(TodaySchedule)).IsRecorded);
        Assert.Equal(cancelled, (await GetListAsync(TodaySchedule)).Cancelled);
    }

    [Fact]
    public async Task TheDateFilterIgnoresACancelledSession()
    {
        Authenticate(Sara);
        using var cancelled = await CancelAsync(TodaySchedule);

        var ids = async (string day) =>
            (
                await client.GetFromJsonAsync<JsonElement>(
                    $"/api/v1/calendar/sessions?from={day}&to={day}"
                )
            )
                .EnumerateArray()
                .Select(x => x.GetProperty("id").GetInt64());
        Assert.DoesNotContain(Programming, await ids("2026-12-03"));
        Assert.Contains(Programming, await ids("2026-12-10"));
    }

    [Fact]
    public async Task WithoutSessionsThereIsNoEvaluationNorEnrollment()
    {
        Authenticate(Sara);
        foreach (var schedule in new[] { PastSchedule, TodaySchedule, FutureSchedule })
        {
            using var response = await CancelAsync(schedule);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Empty(await ApprovalsAsync());
        var item = await CalendarItemAsync();
        Assert.Equal("CANCELLED", item.GetProperty("status").GetString());
        Assert.False(item.GetProperty("isEnrollmentOpen").GetBoolean());
    }

    [Fact]
    public async Task ASessionWithRecordedAttendanceOrAlreadyCancelledCannotBeCancelled()
    {
        Authenticate(Sara);
        await RecordedAsync(PastSchedule, AllOf(true, true, true));
        using var held = await CancelAsync(PastSchedule);
        Assert.Equal(HttpStatusCode.Conflict, held.StatusCode);

        using var first = await CancelAsync(FutureSchedule);
        using var second = await CancelAsync(FutureSchedule);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        using var foreign = await CancelAsync(CancelledSchedule);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);

        Authenticate(Diego);
        using var forbidden = await CancelAsync(TodaySchedule);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task BothChannelsRejectAnEndedProgrammingStillOpenInTheCatalog()
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE training_module_schedule SET session_date = '2026-12-03', start_time = '09:00', end_time = '12:00'
                WHERE training_module_session_id = 900;
            UPDATE person SET formation_condition = 'LEADER' WHERE id = 701;
            """
        );
        // Son las 12:00 en Bolivia: la última sesión acaba de terminar.
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 16, 0, 0, TimeSpan.Zero), Now);
        Authenticate(Diego);
        using var self = await client.PostAsync(
            $"/api/v1/calendar/sessions/{Programming}/enrollments",
            null
        );
        Assert.Equal(HttpStatusCode.Conflict, self.StatusCode);

        Authenticate(Sara);
        using var assisted = await client.PostAsync(
            $"/api/v1/secretariat/participants/701/sessions/{Programming}/enrollments",
            null
        );
        await AssertProblemAsync(
            assisted,
            HttpStatusCode.Conflict,
            "urn:dsc:enrollment:enrollment-closed"
        );
        var item = await CalendarItemAsync();
        Assert.Equal("FINISHED", item.GetProperty("status").GetString());
        Assert.False(item.GetProperty("isEnrollmentOpen").GetBoolean());
    }

    [Fact]
    public async Task APromotedRoverKeepsTheOriginalConditionInTheFirstList()
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO training_module_session (id, training_module_id, training_module_session_status_id)
                VALUES (920, 900, 91), (930, 900, 91);
            INSERT INTO training_module_schedule (id, training_module_session_id, session_date, start_time, end_time, modality, status)
                VALUES (921, 920, '2026-12-03', '12:00', '21:00', 'IN_PERSON', 'SCHEDULED'),
                       (931, 930, '2026-12-03', '12:00', '21:00', 'VIRTUAL', 'SCHEDULED');
            UPDATE person SET formation_condition = 'ROVER' WHERE id = 707;
            """
        );
        var first = await EnrollLuisAsync(920);
        await RecordedAsync(921, Entries((first, true)));
        using var corrected = await client.PostAsJsonAsync(
            $"{ListPath(921)}/corrections",
            Entries((first, false))
        );
        Assert.Equal(HttpStatusCode.OK, corrected.StatusCode);

        await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE person SET formation_condition = 'LEADER' WHERE id = 707;
            INSERT INTO "user" (person_id, username, email, password, user_status_id)
                SELECT 707, 'luis', 'luis@example.test', 'hash', id FROM user_status WHERE code = 'ACTIVE';
            """
        );
        await EnrollLuisAsync(930);

        var before = Assert.Single((await GetListAsync(921)).Attendees);
        var after = Assert.Single((await GetListAsync(931)).Attendees);
        Assert.Equal((707, "ROVER_WITHOUT_ACCOUNT"), (before.PersonId, before.AttendeeType));
        Assert.Equal((707, "LEADER"), (after.PersonId, after.AttendeeType));
        var corrections = await client.GetFromJsonAsync<JsonElement>(
            $"{ListPath(921)}/corrections"
        );
        Assert.Equal(
            "ROVER_WITHOUT_ACCOUNT",
            corrections[0].GetProperty("attendeeType").GetString()
        );
    }

    private async Task<long> EnrollLuisAsync(long programmingId)
    {
        Authenticate(Sara);
        using var response = await client.PostAsync(
            $"/api/v1/secretariat/participants/707/sessions/{programmingId}/enrollments",
            null
        );
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("enrollmentId").GetInt64();
    }

    private async Task<JsonElement> CalendarItemAsync()
    {
        var items = await client.GetFromJsonAsync<JsonElement>("/api/v1/calendar/sessions");
        return items.EnumerateArray().Single(x => x.GetProperty("id").GetInt64() == Programming);
    }
}
