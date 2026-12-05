using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class AttendanceCorrectionsHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    private static string Path(long scheduleId) => $"{ListPath(scheduleId)}/corrections";

    [Fact]
    public async Task EmptyHistory_ReturnsEmptyArray()
    {
        Authenticate(Diego);
        using var response = await client.GetAsync(Path(TodaySchedule));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<Correction[]>())!);
    }

    [Fact]
    public async Task History_ReturnsOnlySessionCorrectionsNewestFirstWithDetails()
    {
        Authenticate(Diego);
        using var first = await RecordAsync(TodaySchedule, AllOf(true, false, false));
        Authenticate(Sara);
        using var second = await RecordAsync(PastSchedule, AllOf(true, false, false));
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO attendance_correction (attendance_list_entry_id, previous_present, new_present, corrected_by_user_id, corrected_at, reason)
            SELECT e.id, false, true, 803, '2026-12-02T12:00:00Z', 'Planilla' FROM attendance_list_entry e JOIN attendance_list l ON l.id = e.attendance_list_id WHERE l.training_module_schedule_id = 902 AND e.training_module_enrollment_id = 943;
            INSERT INTO attendance_correction (attendance_list_entry_id, previous_present, new_present, corrected_by_user_id, corrected_at, reason)
            SELECT e.id, true, false, 801, '2026-12-03T12:00:00Z', NULL FROM attendance_list_entry e JOIN attendance_list l ON l.id = e.attendance_list_id WHERE l.training_module_schedule_id = 902 AND e.training_module_enrollment_id = 941;
            INSERT INTO attendance_correction (attendance_list_entry_id, previous_present, new_present, corrected_by_user_id, corrected_at)
            SELECT e.id, true, false, 803, '2026-12-04T12:00:00Z' FROM attendance_list_entry e JOIN attendance_list l ON l.id = e.attendance_list_id WHERE l.training_module_schedule_id = 901 AND e.training_module_enrollment_id = 941;
            """
        );
        var history = (await client.GetFromJsonAsync<Correction[]>(Path(TodaySchedule)))!;
        Assert.Equal(2, history.Length);
        Assert.Equal(AnaEnrollment, history[0].EnrollmentId);
        Assert.Equal("Ana María Quispe Mamani", history[0].AttendeeFullName);
        Assert.Equal("LEADER", history[0].AttendeeType);
        Assert.True(history[0].PreviousPresent);
        Assert.False(history[0].NewPresent);
        Assert.Null(history[0].Reason);
        Assert.Equal(new UserRef(801, 701, "Diego Flores"), history[0].CorrectedBy);
        Assert.Equal(DateTimeOffset.Parse("2026-12-03T12:00:00Z"), history[0].CorrectedAt);
        Assert.Equal(LuisEnrollment, history[1].EnrollmentId);
        Assert.Equal("Luis Choque", history[1].AttendeeFullName);
        Assert.Equal("ROVER_WITHOUT_ACCOUNT", history[1].AttendeeType);
        Assert.Equal("Planilla", history[1].Reason);
        Assert.Equal(new UserRef(803, 703, "Sara Vidal"), history[1].CorrectedBy);
        Assert.True(history[0].Id > 0);
        Assert.NotEqual(history[0].Id, history[1].Id);
    }

    [Fact]
    public async Task Access_MatchesAttendanceList()
    {
        using var anonymous = await client.GetAsync(Path(TodaySchedule));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        foreach (var actor in new[] { Diego, Sara, Carla })
        {
            Authenticate(actor);
            using var allowed = await client.GetAsync(Path(TodaySchedule));
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }
        foreach (var actor in new[] { Olga, Ana })
        {
            Authenticate(actor);
            using var forbidden = await client.GetAsync(Path(TodaySchedule));
            await AssertProblemAsync(
                forbidden,
                HttpStatusCode.Forbidden,
                "urn:dsc:authorization:forbidden"
            );
        }
        Authenticate(Sara);
        using var missing = await client.GetAsync(Path(999999));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private sealed record Correction(
        long Id,
        long EnrollmentId,
        string AttendeeFullName,
        string AttendeeType,
        bool PreviousPresent,
        bool NewPresent,
        string? Reason,
        UserRef CorrectedBy,
        DateTimeOffset CorrectedAt
    );
}
