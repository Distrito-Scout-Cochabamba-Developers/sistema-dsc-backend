using System.Net;
using System.Net.Http.Json;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>
/// Host HTTP de asignación de revisores: Ana es del grupo Tunari y de la rama Lobatos, con Beto como asesor.
/// Hugo, Iris y Juan son dirigentes que cada caso suma a la Comisión Revisora.
/// </summary>
public abstract class ReviewAssignmentHttpHost(RequirementsPostgres postgres)
    : SubmissionHttpHost(postgres)
{
    protected const string MyAssignments = "/api/v1/me/review-assignments";
    protected const string Assignments = "/api/v1/review-assignments";
    protected const string Members = "/api/v1/review-commission/members";
    protected const long Hugo = 911;
    protected const long Iris = 912;
    protected const long Juan = 913;
    protected const long OtherGroup = 500;
    private long nextLeader = 2000;

    protected sealed record AssignedBookletItem(
        long Id,
        PersonItem Leader,
        string LevelCode,
        BranchItem Branch
    );

    protected sealed record AssignmentItem(
        long Id,
        AssignedBookletItem Booklet,
        string Status,
        DateTime AssignedAt,
        long? PendingSubmissionId
    );

    protected sealed record MembershipChangeItem(
        string Status,
        PersonItem? ChangedBy,
        DateTime ChangedAt,
        string? Reason
    );

    protected sealed record MembershipItem(
        long Id,
        PersonItem Person,
        string Status,
        MembershipChangeItem[] Changes
    );

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO scout_group (id, name) VALUES ({OtherGroup}, 'La Salle');
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT p.id, p.ci, p.nombre, 'Ficticia', s.id FROM person_status s,
                    (VALUES (911, '9100911', 'Hugo'), (912, '9100912', 'Iris'), (913, '9100913', 'Juan')
                    ) AS p(id, ci, nombre)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible)
                VALUES (911, false), (912, false), (913, false);
            """
        );
    }

    /// <summary>Suma a la persona a la Comisión Revisora y devuelve su membresía.</summary>
    protected async Task<long> MemberAsync(
        long personId,
        string branchCode = "CUBS",
        bool sameGroup = false,
        bool ledBranchInThePast = false,
        string status = "ACCEPTED"
    )
    {
        var group = sameGroup ? groupId : OtherGroup;
        var currentBranch = ledBranchInThePast ? "ROVERS" : branchCode;
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO scout_affiliation
                (person_id, scout_group_id, branch_id, scout_position_id, valid_from, valid_until, is_primary)
            SELECT {personId}, {group}, id, {leaderPositionId}, DATE '2022-01-01', NULL, true
            FROM branch WHERE code = {currentBranch}
            """
        );
        if (ledBranchInThePast)
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO scout_affiliation
                    (person_id, scout_group_id, branch_id, scout_position_id, valid_from, valid_until, is_primary)
                SELECT {personId}, {groupId}, id, {leaderPositionId}, DATE '2018-01-01', DATE '2020-01-01', true
                FROM branch WHERE code = {branchCode}
                """
            );
        return await JoinCommissionAsync(personId, status);
    }

    protected async Task<long> JoinCommissionAsync(long personId, string status = "ACCEPTED")
    {
        var ids = await db
            .Database.SqlQuery<long>(
                $"""
                INSERT INTO review_commission_membership (person_id, status, invited_at, expires_at)
                VALUES ({personId}, {status}, now(), now() + interval '7 days') RETURNING id AS "Value"
                """
            )
            .ToListAsync();
        return ids.Single();
    }

    /// <summary>Asigna a la persona cuadernillos de otros dirigentes, con su primer envío en revisión.</summary>
    protected async Task<long[]> LoadAsync(
        long reviewerPersonId,
        int count,
        string bookletStatus = "IN_PROGRESS",
        string assignmentStatus = "ACCEPTED"
    )
    {
        var ids = new long[count];
        for (var i = 0; i < count; i++)
        {
            var id = nextLeader++;
            ids[i] = id;
            var card = $"92{id}";
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                    SELECT {id}, {card}, 'Dirigente', 'Ficticia', id FROM person_status WHERE code = 'ACTIVE';
                INSERT INTO scout_leader (person_id, is_speaker_eligible) VALUES ({id}, false);
                INSERT INTO booklet
                    (id, leader_person_id, training_level_id, status, started_at, branch_id, practice_start_date,
                     cycle_end_date, second_submission_due_date, third_submission_due_date, closed_at, closed_by_person_id, closure_reason)
                    SELECT {id}, {id}, 951, {bookletStatus}, now(), id, DATE '2027-01-30', DATE '2027-04-17',
                        DATE '2027-05-08', DATE '2028-01-30',
                        CASE WHEN {bookletStatus} IN ('LEVEL_CONFIRMED', 'NOT_APPROVED') THEN now() END,
                        CASE WHEN {bookletStatus} IN ('LEVEL_CONFIRMED', 'NOT_APPROVED') THEN {beto} END,
                        CASE WHEN {bookletStatus} = 'NOT_APPROVED' THEN 'Dato de prueba' END
                    FROM branch WHERE code = 'CUBS';
                INSERT INTO submission (booklet_id, number, version, status, submitted_at, submitted_by_person_id)
                    VALUES ({id}, 1, 1, 'UNDER_REVIEW', now(), {beto});
                INSERT INTO review_assignment (booklet_id, reviewer_person_id, status, assigned_at)
                    VALUES ({id}, {reviewerPersonId}, {assignmentStatus}, now());
                """
            );
        }
        return ids;
    }

    /// <summary>Cuadernillo de Ana con el primer envío hecho.</summary>
    protected async Task<BookletItem> SubmittedBookletAsync()
    {
        var booklet = await AdvisedBookletAsync();
        await SubmittedAsync(booklet.Id);
        return await BookletAsync(booklet.Id);
    }

    protected async Task<long?> ReviewerOfAsync(long bookletId)
    {
        Authenticate(Eva, TrainingManager);
        return (await GetAsync<BookletItem>($"{Booklets}/{bookletId}")).Reviewer?.PersonId;
    }

    protected async Task<AssignmentItem[]> AssignmentsAsync(long personId)
    {
        Authenticate(personId);
        return await GetAsync<AssignmentItem[]>(MyAssignments);
    }

    /// <summary>Responde la única asignación pendiente de la persona.</summary>
    protected async Task<AssignmentItem> AnswerAsync(long personId, string action)
    {
        var pending = Assert.Single(await AssignmentsAsync(personId), a => a.Status == "PENDING");
        using var response = await client.PostAsync($"{Assignments}/{pending.Id}/{action}", null);
        return await ReadAsync<AssignmentItem>(response, HttpStatusCode.OK);
    }

    protected async Task<NotificationItem[]> NotificationsAsync(long personId, string type) =>
        [.. (await NotificationsAsync(personId)).Where(n => n.Type == type)];

    protected Task<HttpResponseMessage> RemoveAsync(long membershipId, string? reason = null)
    {
        Authenticate(Eva, TrainingManager, GrantingUser);
        return client.PostAsJsonAsync($"{Members}/{membershipId}/remove", new { reason });
    }

    /// <summary>Cuadernillo de Ana con el primer envío hecho y a Hugo como revisor que ya aceptó.</summary>
    protected async Task<(BookletItem Booklet, SubmissionItem First)> UnderReviewByHugoAsync()
    {
        await MemberAsync(Hugo);
        var booklet = await AdvisedBookletAsync();
        var first = await SubmittedAsync(booklet.Id);
        await AnswerAsync(Hugo, "accept");
        return (booklet, first);
    }

    protected Task<HttpResponseMessage> ReviewAsync(
        long submissionId,
        string? result,
        params (long FileId, string? Text)[] observations
    ) =>
        client.PostAsJsonAsync(
            $"/api/v1/submissions/{submissionId}/review",
            new
            {
                result,
                observations = observations.Select(x => new
                {
                    submissionFileId = x.FileId,
                    text = x.Text,
                }),
            }
        );

    /// <summary>Hugo termina la revisión; observado, con una observación sobre el Excel.</summary>
    protected async Task<SubmissionItem> ReviewedAsync(
        SubmissionItem submission,
        string result = "OBSERVED",
        string text = "Corrige el ciclo de programa."
    )
    {
        Authenticate(Hugo);
        using var response = await ReviewAsync(
            submission.Id,
            result,
            result == "OBSERVED" ? [(ExcelOf(submission), text)] : []
        );
        return await ReadAsync<SubmissionItem>(response, HttpStatusCode.OK);
    }

    protected static long ExcelOf(SubmissionItem submission) =>
        submission.Files.Single(f => f.Kind == "PROGRAM_CYCLE").Id;

    /// <summary>Cuenta activa de una persona nueva con el rol indicado.</summary>
    protected async Task RoleHolderAsync(long id, string role)
    {
        var card = $"94{id}";
        var username = $"rol{id}";
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO role (code, name) VALUES ({role}, {role}) ON CONFLICT (code) DO NOTHING;
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT {id}, {card}, 'Cuenta', 'Ficticia', id FROM person_status WHERE code = 'ACTIVE';
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT {id}, {id}, {username}, {username + "@example.test"}, 'hash', id
                FROM user_status WHERE code = 'ACTIVE';
            INSERT INTO user_role (user_id, role_id, valid_from)
                SELECT {id}, id, DATE '2026-01-01' FROM role WHERE code = {role};
            """
        );
    }

    /// <summary>
    /// Retiene el cuadernillo hasta que todas las peticiones esperan su fila, en el orden recibido, y lo suelta.
    /// </summary>
    protected async Task<HttpResponseMessage[]> CompeteForBookletAsync(
        long bookletId,
        params Func<Task<HttpResponseMessage>>[] requests
    )
    {
        await using var other = OpenDb();
        await using var transaction = await other.Database.BeginTransactionAsync();
        await new BookletRepository(other).LockManyForUpdateAsync([bookletId]);

        var pending = new List<Task<HttpResponseMessage>>();
        foreach (var send in requests)
        {
            pending.Add(send());
            await WaitForBlockedAsync(pending.Count);
        }

        await transaction.RollbackAsync();
        return await Task.WhenAll(pending);
    }

    protected async Task WaitForBlockedAsync(int expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (
            await ScalarAsync(
                """
                SELECT count(*) AS "Value" FROM pg_stat_activity
                WHERE datname = current_database() AND cardinality(pg_blocking_pids(pid)) > 0
                """
            ) < expected
        )
        {
            Assert.True(DateTime.UtcNow < deadline, "Nadie esperó el bloqueo del cuadernillo.");
            await Task.Delay(20);
        }
    }

    /// <summary>
    /// Retiene la Comisión Revisora hasta que todas las peticiones esperan su bloqueo y las suelta a la vez.
    /// </summary>
    protected async Task<HttpResponseMessage[]> CompeteForCommissionAsync(
        params Func<Task<HttpResponseMessage>>[] requests
    )
    {
        await using var other = OpenDb();
        await using var transaction = await other.Database.BeginTransactionAsync();
        await new ReviewCommissionRepository(other).LockAsync(CancellationToken.None);

        var pending = requests.Select(send => send()).ToArray();
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (await WaitingForCommissionAsync() < requests.Length)
        {
            Assert.True(
                DateTime.UtcNow < deadline,
                "Alguna petición no esperó el bloqueo de la Comisión Revisora."
            );
            await Task.Delay(20);
        }

        await transaction.RollbackAsync();
        return await Task.WhenAll(pending);
    }

    private Task<long> WaitingForCommissionAsync() =>
        ScalarAsync(
            """
            SELECT count(*) AS "Value" FROM pg_locks
            WHERE locktype = 'advisory' AND NOT granted
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
            """
        );
}
