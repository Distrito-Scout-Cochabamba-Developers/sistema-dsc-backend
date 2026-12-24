using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.UnitTests.Api;

/// <summary>PostgreSQL rechaza por sí mismo, también en cargas directas, lo que el dominio prohíbe.</summary>
[Collection("Training requirements PostgreSQL 5")]
public class TrainingModelIntegrityTests(RequirementsPostgres postgres)
    : ThirdSubmissionHttpHost(postgres)
{
    private async Task AssertRejectedAsync(string constraint, string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(sql)
        );
        Assert.Equal(constraint, error.ConstraintName);
    }

    [Fact]
    public async Task ReviewResultsNeedTheirEvidence()
    {
        await UnderReviewByHugoAsync();

        await AssertRejectedAsync(
            "ck_submission_first_not_approved",
            "UPDATE submission SET status = 'APPROVED'"
        );
        await AssertRejectedAsync(
            "ck_submission_reviewed",
            "UPDATE submission SET status = 'OBSERVED'"
        );
        await AssertRejectedAsync(
            "ck_submission_observed",
            $"""
            UPDATE submission SET status = 'OBSERVED';
            INSERT INTO submission_review (submission_id, reviewer_person_id, finished_at)
                SELECT id, {Hugo}, now() FROM submission;
            """
        );
        await AssertRejectedAsync(
            "ux_submission_booklet_under_review",
            $"""
            INSERT INTO submission (booklet_id, number, version, status, submitted_at, submitted_by_person_id)
                SELECT booklet_id, 2, 1, 'UNDER_REVIEW', now(), {beto} FROM submission
            """
        );

        // Con su evidencia en la misma transacción se admite, sin importar el orden.
        await ObserveSubmissionsAsync(db, Hugo);
        await AssertRejectedAsync("ck_submission_observed", "DELETE FROM file_observation");
    }

    [Fact]
    public async Task AnObservationMustBeAboutAFileOfTheReviewedSubmission()
    {
        var booklet = await ReadyForThirdAsync();
        Assert.Equal(3, booklet.NextSubmission!.Number);

        await AssertRejectedAsync(
            "FK_file_observation_submission_file_submission_file_id_submiss~",
            """
            INSERT INTO file_observation (submission_id, review_id, submission_file_id, text)
                SELECT r.submission_id, r.id, f.id, 'De otro envío'
                FROM submission_review r
                JOIN submission s ON s.id = r.submission_id AND s.number = 2
                JOIN submission other ON other.booklet_id = s.booklet_id AND other.number = 1
                JOIN submission_file f ON f.submission_id = other.id
                WHERE NOT EXISTS (SELECT 1 FROM file_observation o WHERE o.submission_file_id = f.id)
                LIMIT 1
            """
        );
    }

    [Fact]
    public async Task EveryThirdSubmissionAndOnlyItHasAModuleCheck()
    {
        var booklet = await ReadyForThirdAsync();

        await AssertRejectedAsync(
            "ck_submission_module_check",
            $"""
            INSERT INTO submission (booklet_id, number, version, status, submitted_at, submitted_by_person_id)
                VALUES ({booklet.Id}, 3, 1, 'UNDER_REVIEW', now(), {beto})
            """
        );
        await AssertRejectedAsync(
            "ck_submission_module_check",
            "INSERT INTO submission_module_check (submission_id, as_of) SELECT id, now() FROM submission WHERE number = 2"
        );
    }

    [Theory]
    [InlineData(
        "status = 'NOT_APPROVED', closed_at = now(), closed_by_person_id = leader_person_id"
    )]
    [InlineData(
        "status = 'NOT_APPROVED', closed_at = now(), closed_by_person_id = leader_person_id, closure_reason = '  '"
    )]
    [InlineData("status = 'LEVEL_CONFIRMED', closed_at = now()")]
    [InlineData("closed_at = now()")]
    public async Task AClosureNeedsWhoWhenAndWhy(string changes)
    {
        await StartAsync(beto);
        await AssertRejectedAsync("ck_booklet_closure", $"UPDATE booklet SET {changes}");
    }

    [Fact]
    public async Task AConfirmationCannotUseTheGrantOfAnotherLeader()
    {
        await ApproveAsync(Recent, Legal);
        var booklet = await ApprovedThirdAsync(Legal);
        await GrantAsync(Hugo, "IM I-II");

        await AssertRejectedAsync(
            "FK_level_confirmation_scout_leader_training_level_granted_leve~",
            $"""
            INSERT INTO level_confirmation (submission_id, booklet_id, person_id, training_level_id, granted_level_id)
                SELECT s.id, b.id, b.leader_person_id, b.training_level_id, g.id
                FROM booklet b
                JOIN submission s ON s.booklet_id = b.id AND s.number = 3
                JOIN scout_leader_training_level g ON g.person_id = {Hugo} AND g.training_level_id = b.training_level_id
                WHERE b.id = {booklet.Id}
            """
        );
    }
}

[Collection("Training requirements PostgreSQL 5")]
public class AttendanceIntegrityTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    [Fact]
    public async Task AnEntryCannotMixProgrammings()
    {
        Authenticate(Sara);
        using var recorded = await RecordAsync(PastSchedule, AllOf(true, true, true));

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                $"""
                INSERT INTO attendance_list_entry (attendance_list_id, training_module_session_id, training_module_enrollment_id, present)
                    SELECT id, training_module_session_id, {CancelledAnaEnrollment}, true FROM attendance_list
                """
            )
        );

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
    }

    [Theory]
    [InlineData("status = 'CANCELLED'")]
    [InlineData("cancellation_reason = 'Lluvia'")]
    public async Task ACancelledSessionNeedsWhoAndWhen(string changes)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                $"UPDATE training_module_schedule SET {changes} WHERE id = 901"
            )
        );
        Assert.Equal("ck_training_module_schedule_status", error.ConstraintName);
    }
}
