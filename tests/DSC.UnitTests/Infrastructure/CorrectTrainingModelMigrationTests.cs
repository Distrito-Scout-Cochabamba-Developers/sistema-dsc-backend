using DSC.Domain.Enums;
using DSC.Infrastructure.Persistence;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DSC.UnitTests.Infrastructure;

/// <summary>Paso desde la última migración anterior con datos sintéticos, y vuelta.</summary>
[Collection("Training requirements PostgreSQL 6")]
public class CorrectTrainingModelMigrationTests(RequirementsPostgres postgres)
{
    private const string Previous = "20261223173841_AddThirdSubmissionModules";

    private const string People = """
        INSERT INTO training_line (id, code, name) VALUES (1, 'PJ', 'Programa de Jóvenes');
        INSERT INTO training_level (id, code, name, training_line_id) VALUES (1, 'IM I-II', 'Insignia de Madera I-II', 1);
        INSERT INTO training_module (id, name) VALUES (1, 'Obligatorio'), (2, 'Voluntario');
        INSERT INTO training_module_session_status (id, code, name) VALUES (1, 'OPEN', 'Abierta');
        INSERT INTO enrollment_source (id, code, name)
            VALUES (1, 'AUTHENTICATED_USER', 'Usuario'), (2, 'SECRETARIAT', 'Secretaría'), (3, 'QR_CODE', 'QR');
        INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id, formation_condition)
            SELECT p.id, 'M' || p.id, 'Persona', 'Prueba', s.id, p.condition FROM person_status s,
                (VALUES (1, 'LEADER'), (2, 'LEADER'), (3, NULL), (4, 'ROVER')) AS p(id, condition)
            WHERE s.code = 'ACTIVE';
        INSERT INTO scout_leader (person_id) VALUES (1), (2);
        INSERT INTO "user" (id, person_id, username, email, password, user_status_id, created_at)
            SELECT u.id, u.id, 'u' || u.id, 'u' || u.id || '@example.test', 'hash', s.id, u.created::timestamptz
            FROM user_status s, (VALUES (1, '2026-01-01'), (2, '2026-01-01'), (4, '2026-12-20')) AS u(id, created)
            WHERE s.code = 'ACTIVE';
        """;

    private const string Attendance = """
        INSERT INTO training_module_session (id, training_module_id, training_module_session_status_id)
            VALUES (1, 1, 1);
        INSERT INTO training_module_schedule (id, training_module_session_id, part_number, session_date, start_time, end_time, custom_location)
            VALUES (1, 1, 1, '2026-12-01', '09:00', '12:00', 'Salón B'),
                   (2, 1, 2, '2026-12-02', '09:00', '12:00', 'https://meet.example.test/x');
        INSERT INTO training_module_instructor (training_module_session_id, training_module_schedule_id, person_id)
            VALUES (1, NULL, 1), (1, 2, 2);
        INSERT INTO training_module_enrollment
            (id, training_module_session_id, person_id, enrollment_source_id, formation_condition, rover_without_account, attended, created_at)
            VALUES (1, 1, 1, 1, 'LEADER', NULL, true, '2026-11-20'), (2, 1, 3, 2, NULL, true, false, '2026-11-20'),
                   (3, 1, 4, 2, 'ROVER', NULL, false, '2026-11-20');
        INSERT INTO "ModuleAttendances" ("Id", "TrainingModuleId", "ScoutLeaderId", "RegisteredAt")
            VALUES (gen_random_uuid(), 1, 1, now());
        INSERT INTO attendance_list (id, training_module_schedule_id, recorded_by_user_id, recorded_at) VALUES (1, 1, 1, now());
        INSERT INTO attendance_list_entry (attendance_list_id, training_module_enrollment_id, present)
            VALUES (1, 1, true), (1, 2, false), (1, 3, true);
        """;

    private const string Confirmed = """
        INSERT INTO booklet (id, leader_person_id, training_level_id, status, started_at, closed_at, closed_by_person_id)
            VALUES (1, 1, 1, 'LEVEL_CONFIRMED', '2026-01-01', '2026-12-10', 2);
        INSERT INTO submission (id, booklet_id, number, version, status, submitted_at, submitted_by_person_id)
            VALUES (1, 1, 1, 1, 'OBSERVED', '2026-02-01', 2), (2, 1, 2, 1, 'APPROVED', '2026-03-01', 2),
                   (3, 1, 3, 1, 'APPROVED', '2026-12-01', 2);
        INSERT INTO submission_review (id, submission_id, reviewer_person_id, finished_at)
            VALUES (1, 1, 2, now()), (2, 2, 2, now()), (3, 3, 2, now());
        INSERT INTO file (id, original_name, storage_path, mime_type, file_size_bytes, purpose)
            VALUES (1, 'c.pdf', 'x', 'application/pdf', 1, 'SUBMISSION_BOOKLET');
        INSERT INTO submission_file (id, submission_id, file_id, kind) VALUES (1, 1, 1, 'BOOKLET');
        INSERT INTO file_observation (review_id, submission_file_id, text) VALUES (1, 1, 'Falta algo');
        INSERT INTO submission_module_check (submission_id, as_of) VALUES (3, '2026-12-01');
        INSERT INTO presented_module (submission_id, training_module_id, name, is_mandatory, approval_date)
            VALUES (3, 1, 'Obligatorio', true, '2026-05-01'), (3, 2, 'Voluntario', false, '2026-05-01');
        INSERT INTO scout_leader_training_level
            (id, person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at, withdrawn_at, withdrawn_by_user_id, withdrawal_reason)
            VALUES (1, 1, 1, 'LEVEL_CONFIRMATION', '2026-12-10', 2, '2026-12-10', '2026-12-12', 2, 'Error'),
                   (2, 1, 1, 'MANUAL_REGISTRATION', '2026-12-13', 2, '2026-12-13', NULL, NULL, NULL);
        INSERT INTO voluntary_module_use (person_id, training_module_id, granted_level_id) VALUES (1, 2, 1);
        """;

    [Fact]
    public async Task KeepsWhatCanBeProvenAndCanBeRevertedAndReapplied()
    {
        await using var lease = await postgres.CreateDatabase(migrate: false, seed: false);
        var db = lease.Context;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Previous);
        await db.Database.ExecuteSqlRawAsync(People + Attendance + Confirmed);

        await migrator.MigrateAsync();
        await AssertMigratedAsync(db);

        await migrator.MigrateAsync(Previous);
        Assert.Equal(
            1,
            await CountAsync(
                db,
                "SELECT count(*)::int AS \"Value\" FROM voluntary_module_use WHERE person_id = 1 AND training_module_id = 2 AND granted_level_id = 1"
            )
        );

        await migrator.MigrateAsync();
        await AssertMigratedAsync(db);
    }

    private static async Task AssertMigratedAsync(ScoutDbContext db)
    {
        db.ChangeTracker.Clear();
        var schedules = await db
            .TrainingModuleSchedules.AsNoTracking()
            .Include(x => x.Instructor)
            .OrderBy(x => x.Id)
            .ToListAsync();
        Assert.Equal(
            [SessionModality.InPerson, SessionModality.Virtual],
            schedules.Select(x => x.Modality)
        );
        Assert.All(schedules, x => Assert.Equal(TrainingSessionStatus.Scheduled, x.Status));
        Assert.Equal([1L, 2L], schedules.Select(x => x.Instructor!.PersonId!.Value));

        var enrollments = await db
            .TrainingModuleEnrollments.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new { x.FormationCondition, x.HadAccount })
            .ToListAsync();
        // La cuenta del tercero es posterior a su inscripción.
        Assert.Equal(
            [("LEADER", true), ("ROVER", false), ("ROVER", false)],
            enrollments.Select(x => (x.FormationCondition!, x.HadAccount))
        );
        Assert.Equal(
            3,
            await db.AttendanceListEntries.CountAsync(x => x.TrainingModuleSessionId == 1)
        );
        Assert.Equal(1, (await db.FileObservations.AsNoTracking().SingleAsync()).SubmissionId);

        var confirmation = await db
            .LevelConfirmations.AsNoTracking()
            .Include(x => x.VoluntaryUses)
            .SingleAsync();
        Assert.Equal(
            (3L, 1L, 1L),
            (confirmation.SubmissionId, confirmation.BookletId, confirmation.GrantedLevelId)
        );
        Assert.Equal([2L], confirmation.VoluntaryUses.Select(x => x.TrainingModuleId));

        Assert.False(await db.EnrollmentSources.AnyAsync(x => x.Code == "QR_CODE"));
        Assert.Equal(
            0,
            await CountAsync(
                db,
                """
                SELECT count(*)::int AS "Value" FROM information_schema.columns
                WHERE table_schema = 'public' AND (table_name = 'ModuleAttendances'
                    OR column_name IN ('attended', 'attendance_registered_at', 'rover_without_account', 'qr_token'))
                """
            )
        );
    }

    [Theory]
    [InlineData("UPDATE submission SET status = 'APPROVED' WHERE id = 1", "primer envío aprobado")]
    [InlineData("DELETE FROM submission_review WHERE id = 2", "sin revisión")]
    [InlineData("DELETE FROM file_observation", "sin observaciones")]
    [InlineData("DELETE FROM presented_module; DELETE FROM submission_module_check", "cotejo")]
    [InlineData(
        "DELETE FROM voluntary_module_use; DELETE FROM scout_leader_training_level",
        "nivel otorgado"
    )]
    public async Task StopsInsteadOfInventingEvidence(string change, string problem)
    {
        await using var lease = await postgres.CreateDatabase(migrate: false, seed: false);
        var db = lease.Context;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Previous);
        await db.Database.ExecuteSqlRawAsync(People + Confirmed + change);

        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync());

        Assert.Contains(problem, error.MessageText);
        Assert.Contains(
            await db.Database.GetPendingMigrationsAsync(),
            x => x.EndsWith("_CorrectTrainingModel")
        );
    }

    private static Task<int> CountAsync(ScoutDbContext db, string sql) =>
        db.Database.SqlQueryRaw<int>(sql).SingleAsync();
}
