using System.Net;
using System.Net.Http.Json;
using DSC.Application.Commands;
using DSC.Domain.Exceptions;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 2")]
public class AttendanceCorrectionScenariosHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    [Fact]
    public async Task UnauthorizedAttendanceDoesNotWaitForProgrammingLock()
    {
        Authenticate(Ana);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM training_module_session WHERE id = 900 FOR UPDATE"
        );
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var response = await RecordAsync(TodaySchedule, AllOf(true, true, true))
            .WaitAsync(timeout.Token);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CapacityExpansionWaitsForCancellationAndRejectsCancelledSession()
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM training_module_session WHERE id = 900 FOR UPDATE"
        );
        var blocker = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        var pending = Task.Run(async () =>
        {
            using var scope = app.Services.CreateScope();
            var repository =
                scope.ServiceProvider.GetRequiredService<DSC.Domain.Repositories.ITrainingModuleSessionRepository>();
            return await Record.ExceptionAsync(() =>
                repository.ExpandCapacityAsync(Programming, null)
            );
        });
        await AssertBlockedByAsync(blocker);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_session SET training_module_session_status_id = 92 WHERE id = 900"
        );
        await transaction.CommitAsync();
        Assert.NotNull(await pending);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditOrCancellationWaitsForAttendanceCommit(bool cancel)
    {
        Authenticate(Sara);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM training_module_session WHERE id = 900 FOR UPDATE"
        );
        var blocker = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        var pending = cancel
            ? client.PostAsync("/api/v1/admin/sessions/900/cancel", null)
            : client.PutAsJsonAsync(
                "/api/v1/admin/sessions/900",
                new
                {
                    instructor = TestInstructor.Common,
                    schedules = new[]
                    {
                        new
                        {
                            id = 901,
                            partNumber = 1,
                            sessionDate = "2026-11-26",
                            startTime = "09:00",
                            endTime = "12:00",
                            modality = "IN_PERSON",
                        },
                        new
                        {
                            id = 902,
                            partNumber = 2,
                            sessionDate = "2026-12-03",
                            startTime = "09:00",
                            endTime = "12:00",
                            modality = "IN_PERSON",
                        },
                        new
                        {
                            id = 903,
                            partNumber = 3,
                            sessionDate = "2026-12-11",
                            startTime = "09:00",
                            endTime = "12:00",
                            modality = "IN_PERSON",
                        },
                    },
                }
            );
        await AssertBlockedByAsync(blocker);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO attendance_list (training_module_schedule_id, training_module_session_id, recorded_by_user_id, recorded_at) VALUES (902, 900, 803, '2026-12-03T16:00:00Z')"
        );
        await transaction.CommitAsync();
        using var response = await pending;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(
            await db
                .AttendanceLists.AsNoTracking()
                .AnyAsync(x => x.TrainingModuleScheduleId == TodaySchedule)
        );
        Assert.Equal(
            new DateOnly(2026, 12, 10),
            (
                await db
                    .TrainingModuleSchedules.AsNoTracking()
                    .SingleAsync(x => x.Id == FutureSchedule)
            ).SessionDate
        );
    }

    [Fact]
    public async Task AttendanceWaitsForScheduleEditCommit()
    {
        Authenticate(Sara);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM training_module_session WHERE id = 900 FOR UPDATE"
        );
        var blocker = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        var pending = RecordAsync(TodaySchedule, AllOf(true, true, true));
        await AssertBlockedByAsync(blocker);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET session_date = '2026-12-11' WHERE id = 903"
        );
        await transaction.CommitAsync();
        using var response = await pending;
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True((await GetListAsync(TodaySchedule)).IsRecorded);
        Assert.Equal(
            new DateOnly(2026, 12, 11),
            (
                await db
                    .TrainingModuleSchedules.AsNoTracking()
                    .SingleAsync(x => x.Id == FutureSchedule)
            ).SessionDate
        );
    }

    [Fact]
    public async Task AttendanceWaitsForCancellationCommitAndRejectsCancelledSession()
    {
        Authenticate(Sara);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM training_module_session WHERE id = 900 FOR UPDATE"
        );
        var blocker = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        var pending = RecordAsync(TodaySchedule, AllOf(true, true, true));
        await AssertBlockedByAsync(blocker);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_session SET training_module_session_status_id = 92 WHERE id = 900"
        );
        await transaction.CommitAsync();
        using var response = await pending;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(
            await db
                .AttendanceLists.AsNoTracking()
                .AnyAsync(x => x.TrainingModuleScheduleId == TodaySchedule)
        );
    }

    [Fact]
    public async Task CorrectionWaitsForTheProgrammingChangeAndEvaluatesWithIt()
    {
        Authenticate(Sara);
        using var past = await RecordAsync(PastSchedule, AllOf(true, true, true));
        using var today = await RecordAsync(TodaySchedule, AllOf(false, true, true));
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM training_module_session WHERE id = 900 FOR UPDATE"
        );
        var blocker = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        var pending = client.PostAsJsonAsync(
            $"{ListPath(TodaySchedule)}/corrections",
            Entries((AnaEnrollment, true))
        );
        await AssertBlockedByAsync(blocker);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE training_module_schedule SET status = 'CANCELLED', cancelled_at = '2026-12-03T16:00:00Z', cancelled_by_user_id = 803 WHERE id = 903"
        );
        await transaction.CommitAsync();
        using var response = await pending;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var approvals = await db.ModuleApprovals.AsNoTracking().ToListAsync();
        Assert.Equal(3, approvals.Count);
        Assert.All(approvals, approval => Assert.True(approval.Approved));
    }

    private async Task AssertBlockedByAsync(int blocker)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var connection = new NpgsqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(timeout.Token);
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE @pid = ANY(pg_blocking_pids(pid)))",
            connection
        );
        command.Parameters.AddWithValue("pid", blocker);
        while (!(bool)(await command.ExecuteScalarAsync(timeout.Token))!)
            await Task.Delay(25, timeout.Token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EnrollmentChannelsRejectRecordedAttendance(bool secretariat)
    {
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE person SET formation_condition = 'LEADER' WHERE id = 701"
        );
        Authenticate(Sara);
        using var recorded = await RecordAsync(TodaySchedule, AllOf(true, true, true));
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        Authenticate(secretariat ? Sara : Diego);
        var url = secretariat
            ? $"/api/v1/secretariat/participants/{Diego.PersonId}/sessions/{Programming}/enrollments"
            : $"/api/v1/calendar/sessions/{Programming}/enrollments";
        using var response = await client.PostAsync(url, null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(
            await db.TrainingModuleEnrollments.AnyAsync(e =>
                e.PersonId == Diego.PersonId && e.TrainingModuleSessionId == Programming
            )
        );
    }

    [Fact]
    public async Task EnrollmentIsRejectedAfterAttendanceIsRecorded()
    {
        Authenticate(Sara);
        using var recorded = await RecordAsync(TodaySchedule, AllOf(true, true, true));
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        db.ChangeTracker.Clear();
        var handler = new EnrollParticipantInSessionCommandHandler(
            new TrainingModuleSessionRepository(
                db,
                app.Services.GetRequiredService<TimeProvider>()
            ),
            new UnitOfWork(db)
        );
        var error = await Assert.ThrowsAsync<EnrollmentAttendanceRecordedException>(() =>
            handler.HandleAsync(
                new(Programming, Diego.PersonId, "AUTHENTICATED_USER", "Usuario", null)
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
            new TrainingModuleSessionRepository(
                db,
                app.Services.GetRequiredService<TimeProvider>()
            ),
            new UnitOfWork(db)
        );
        await handler.HandleAsync(
            new(Programming, Diego.PersonId, "AUTHENTICATED_USER", "Usuario", null)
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
                    new(Programming, Diego.PersonId, "AUTHENTICATED_USER", "Usuario", null)
                )
            );
        });
        await Task.Delay(300);
        Assert.False(attempt.IsCompleted);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO attendance_list (training_module_schedule_id, training_module_session_id, recorded_by_user_id, recorded_at) VALUES (902, 900, 803, '2026-12-03T16:00:00Z')"
        );
        await transaction.CommitAsync();
        var error = Assert.IsType<EnrollmentAttendanceRecordedException>(await attempt);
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
