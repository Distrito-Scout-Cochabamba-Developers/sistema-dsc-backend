using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class AttendanceCorrectionScenariosHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    [Fact]
    public async Task SecretaryCorrectsAbsence_RejectsOtherRoles_AndSeesBothAuditEvents()
    {
        Authenticate(Sara);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET session_date = '2026-12-02' WHERE id = 903"
        );
        foreach (var schedule in new[] { PastSchedule, TodaySchedule, FutureSchedule })
        {
            using var recorded = await RecordAsync(
                schedule,
                AllOf(schedule != TodaySchedule, true, true)
            );
            Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        }

        var path = $"{ListPath(TodaySchedule)}/corrections";
        var correction = new
        {
            entries = new[] { new { enrollmentId = AnaEnrollment, present = true } },
            reason = "Planilla",
        };
        foreach (var actor in new[] { Diego, Carla })
        {
            Authenticate(actor);
            using var forbidden = await client.PostAsJsonAsync(path, correction);
            await AssertProblemAsync(
                forbidden,
                HttpStatusCode.Forbidden,
                "urn:dsc:authorization:forbidden"
            );
        }

        Authenticate(Sara);
        using var corrected = await client.PostAsJsonAsync(path, correction);
        Assert.Equal(HttpStatusCode.OK, corrected.StatusCode);
        Assert.True(
            (await GetListAsync(TodaySchedule))
                .Attendees.Single(x => x.EnrollmentId == AnaEnrollment)
                .Present
        );
        Assert.True(
            (
                await db
                    .ModuleApprovals.AsNoTracking()
                    .SingleAsync(x => x.TrainingModuleEnrollmentId == AnaEnrollment)
            ).Approved
        );

        using var second = await client.PostAsJsonAsync(
            path,
            new
            {
                entries = new[] { new { enrollmentId = LuisEnrollment, present = false } },
                reason = (string?)null,
            }
        );
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var history = (await client.GetFromJsonAsync<Correction[]>(path))!;
        Assert.Equal(2, history.Length);
        var ana = Assert.Single(history, x => x.EnrollmentId == AnaEnrollment);
        Assert.False(ana.PreviousPresent);
        Assert.True(ana.NewPresent);
        Assert.Equal("Planilla", ana.Reason);
        Assert.Equal(new UserRef(Sara.UserId, Sara.PersonId, "Sara Vidal"), ana.CorrectedBy);
        Assert.Equal(Now, ana.CorrectedAt);
        var luis = Assert.Single(history, x => x.EnrollmentId == LuisEnrollment);
        Assert.True(luis.PreviousPresent);
        Assert.False(luis.NewPresent);
        Assert.Null(luis.Reason);
        Assert.Equal(ana.CorrectedBy, luis.CorrectedBy);
        Assert.Equal(Now, luis.CorrectedAt);
    }

    private sealed record Correction(
        long EnrollmentId,
        bool PreviousPresent,
        bool NewPresent,
        string? Reason,
        UserRef CorrectedBy,
        DateTimeOffset CorrectedAt
    );
}
