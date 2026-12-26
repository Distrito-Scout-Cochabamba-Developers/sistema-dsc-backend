using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>Las sesiones de la programación 900 van de 09:00 a 12:00 en Bolivia (13:00 a 16:00 UTC).</summary>
[Collection("Training requirements PostgreSQL")]
public class AttendanceRecordingPeriodHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    private const string NotStarted = "urn:dsc:attendance:session-not-started";
    private const string Closed = "urn:dsc:attendance:recording-closed";
    private const string Forbidden = "urn:dsc:authorization:forbidden";

    private static readonly Actor DiegoAsSecretary = Diego with { Role = "DISTRICT_SECRETARY" };

    private static Actor ActorNamed(string name) =>
        name switch
        {
            nameof(Diego) => Diego,
            nameof(Sara) => Sara,
            nameof(Carla) => Carla,
            _ => DiegoAsSecretary,
        };

    private void SetBoliviaTime(string localTime) =>
        clock.UtcNow = DateTimeOffset.Parse(localTime + "-04:00");

    private async Task<SessionItem> GetSessionAsync(long scheduleId, string query = "") =>
        (await client.GetFromJsonAsync<SessionItem[]>(SessionsPath + query))!.Single(session =>
            session.ScheduleId == scheduleId
        );

    private async Task AssertRejectedAsync(long scheduleId, string type, string block)
    {
        using var response = await RecordAsync(scheduleId, AllOf(true, true, true));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, type);
        var list = await GetListAsync(scheduleId);
        Assert.False(list.IsRecorded);
        Assert.False(list.CanRecord);
        Assert.Equal(block, list.RecordingBlock);
    }

    private async Task AssertRecordedAsync(long scheduleId)
    {
        var list = await GetListAsync(scheduleId);
        Assert.True(list.CanRecord);
        Assert.Null(list.RecordingBlock);

        using var response = await RecordAsync(scheduleId, AllOf(true, true, true));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData("2026-12-03T00:00", nameof(Diego))]
    [InlineData("2026-12-03T08:59", nameof(Diego))]
    [InlineData("2026-12-03T08:59", nameof(Sara))]
    [InlineData("2026-12-03T08:59", nameof(Carla))]
    [InlineData("2026-12-03T08:59", nameof(DiegoAsSecretary))]
    public async Task NobodyRecordsBeforeTheSessionStarts(string localTime, string actor)
    {
        SetBoliviaTime(localTime);
        Authenticate(ActorNamed(actor));

        await AssertRejectedAsync(TodaySchedule, NotStarted, "NOT_STARTED");
    }

    [Theory]
    [InlineData(nameof(Diego))]
    [InlineData(nameof(Sara))]
    public async Task RecordingOpensExactlyWhenTheSessionStarts(string actor)
    {
        SetBoliviaTime("2026-12-03T09:00");
        Authenticate(ActorNamed(actor));

        await AssertRecordedAsync(TodaySchedule);
    }

    [Fact]
    public async Task Instructor_RecordsUntilTheLastSessionOfTheProgrammingEnds()
    {
        SetBoliviaTime("2026-12-10T11:59");
        Authenticate(Diego);

        await AssertRecordedAsync(TodaySchedule);
    }

    [Theory]
    [InlineData("2026-12-10T12:00")]
    [InlineData("2026-12-10T12:01")]
    public async Task Instructor_DoesNotRecordOnceTheLastSessionEnds(string localTime)
    {
        SetBoliviaTime(localTime);
        Authenticate(Diego);

        await AssertRejectedAsync(TodaySchedule, Closed, "CLOSED");
        var session = await GetSessionAsync(TodaySchedule);
        Assert.False(session.CanRecord);
        Assert.Equal("CLOSED", session.RecordingBlock);
    }

    [Theory]
    [InlineData("2026-12-03T11:59", true)]
    [InlineData("2026-12-03T12:00", false)]
    public async Task ACancelledLastSessionDoesNotExtendTheInstructorsPeriod(
        string localTime,
        bool open
    )
    {
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET status = 'CANCELLED', cancelled_at = '2026-12-01T16:00:00Z', cancelled_by_user_id = 803 WHERE id = 903"
        );
        SetBoliviaTime(localTime);
        Authenticate(Diego);

        if (open)
            await AssertRecordedAsync(TodaySchedule);
        else
            await AssertRejectedAsync(TodaySchedule, Closed, "CLOSED");
    }

    [Theory]
    [InlineData(nameof(Sara))]
    [InlineData(nameof(Carla))]
    [InlineData(nameof(DiegoAsSecretary))]
    public async Task RegistrationRoles_RecordWithoutADeadline(string actor)
    {
        SetBoliviaTime("2027-06-01T10:00");
        Authenticate(ActorNamed(actor));

        Assert.True((await GetSessionAsync(TodaySchedule, "?scope=all")).CanRecord);
        await AssertRecordedAsync(TodaySchedule);
    }

    [Fact]
    public async Task DateFilterDoesNotShortenTheInstructorsPeriod()
    {
        SetBoliviaTime("2026-12-04T10:00");
        Authenticate(Diego);

        var session = await GetSessionAsync(TodaySchedule, "?to=2026-12-03");

        Assert.True(session.CanRecord);
        Assert.Null(session.RecordingBlock);
    }

    [Fact]
    public async Task Instructor_StillReadsTheRecordedListAfterThePeriod()
    {
        Authenticate(Diego);
        using var recorded = await RecordAsync(TodaySchedule, AllOf(true, false, true));
        SetBoliviaTime("2027-06-01T10:00");

        var list = await GetListAsync(TodaySchedule);

        Assert.True(list.IsRecorded);
        Assert.False(list.CanRecord);
        Assert.Null(list.RecordingBlock);
        Assert.Contains(list.Attendees, attendee => attendee.Present == true);
    }

    [Fact]
    public async Task ThePeriodIsEvaluatedAfterWaitingForTheProgrammingLock()
    {
        SetBoliviaTime("2026-12-10T11:59");
        Authenticate(Diego);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM training_module_session WHERE id = 900 FOR UPDATE"
        );
        var pending = RecordAsync(TodaySchedule, AllOf(true, true, true));
        await db.AssertBlockedByAsync(db);
        SetBoliviaTime("2026-12-10T12:00");
        await transaction.CommitAsync();

        using var response = await pending;

        await AssertProblemAsync(response, HttpStatusCode.Conflict, Closed);
    }

    [Fact]
    public async Task Instructor_CannotSeeOrRecordAnotherInstructorsSessionOfTheSameProgramming()
    {
        Authenticate(Diego);

        using var read = await client.GetAsync(ListPath(PastSchedule));
        using var corrections = await client.GetAsync($"{ListPath(PastSchedule)}/corrections");
        using var all = await client.GetAsync($"{SessionsPath}?scope=all");
        using var record = await RecordAsync(PastSchedule, AllOf(true, true, true));
        var mine = (await client.GetFromJsonAsync<SessionItem[]>(SessionsPath))!;

        foreach (var response in new[] { read, corrections, all, record })
            await AssertProblemAsync(response, HttpStatusCode.Forbidden, Forbidden);
        Assert.DoesNotContain(mine, session => session.ScheduleId == PastSchedule);
        Assert.Contains(mine, session => session.ScheduleId == TodaySchedule);
        Assert.False(await db.AttendanceLists.AsNoTracking().AnyAsync());
    }
}
