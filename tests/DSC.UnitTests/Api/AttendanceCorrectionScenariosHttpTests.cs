using System.Net;
using System.Net.Http.Json;
using DSC.Application.Commands;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class AttendanceCorrectionScenariosHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    [Fact]
    public async Task EnrollmentIsRejectedAfterAttendanceIsRecorded()
    {
        Authenticate(Sara);
        using var recorded = await RecordAsync(TodaySchedule, AllOf(true, true, true));
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        db.ChangeTracker.Clear();
        var handler = new EnrollParticipantInSessionCommandHandler(
            new TrainingModuleSessionRepository(db),
            new UnitOfWork(db)
        );
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new(Programming, Diego.PersonId, "AUTHENTICATED_USER", "Usuario", null, false)
            )
        );
        Assert.Contains("asistencia", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AttendanceWaitsForEnrollmentAndRejectsStaleRoster()
    {
        Authenticate(Sara);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var handler = new EnrollParticipantInSessionCommandHandler(
            new TrainingModuleSessionRepository(db),
            new UnitOfWork(db)
        );
        await handler.HandleAsync(
            new(Programming, Diego.PersonId, "AUTHENTICATED_USER", "Usuario", null, false)
        );
        var record = RecordAsync(TodaySchedule, AllOf(true, true, true));
        await Task.Delay(300);
        Assert.False(record.IsCompleted);
        await transaction.CommitAsync();
        using var response = await record;
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False((await GetListAsync(TodaySchedule)).IsRecorded);
    }

    [Fact]
    public async Task EnrollmentWaitsForAttendanceAndIsRejected()
    {
        Authenticate(Sara);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM training_module_session WHERE id = 900 FOR UPDATE"
        );
        var attempt = Task.Run(async () =>
        {
            using var scope = app.Services.CreateScope();
            var handler =
                scope.ServiceProvider.GetRequiredService<EnrollParticipantInSessionCommandHandler>();
            return await Record.ExceptionAsync(() =>
                handler.HandleAsync(
                    new(Programming, Diego.PersonId, "AUTHENTICATED_USER", "Usuario", null, false)
                )
            );
        });
        await Task.Delay(300);
        Assert.False(attempt.IsCompleted);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO attendance_list (training_module_schedule_id, recorded_by_user_id, recorded_at) VALUES (902, 803, '2026-12-03T16:00:00Z')"
        );
        await transaction.CommitAsync();
        var error = Assert.IsType<InvalidOperationException>(await attempt);
        Assert.Contains("asistencia", error.Message, StringComparison.OrdinalIgnoreCase);
    }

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
