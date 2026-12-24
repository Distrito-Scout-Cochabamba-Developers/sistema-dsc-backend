using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>
/// Host HTTP de cuadernillos: Ana es dirigente sin niveles; Beto y Carla, asesores elegibles; Dora, dirigente
/// no elegible; Eva no es dirigente.
/// </summary>
public abstract class BookletHttpHost(RequirementsPostgres postgres)
    : BranchHistoryHttpHost(postgres)
{
    protected const string MyBooklets = "/api/v1/me/booklets";
    protected const string Booklets = "/api/v1/booklets";
    protected const string MyAdvisories = "/api/v1/me/advisories";
    protected const string Advisories = "/api/v1/advisories";
    protected const long Carla = 901;
    protected const long Dora = 902;
    protected const long Eva = 903;
    protected const string TrainingManager = "DISTRICT_TRAINING_MANAGER";
    protected const string AdultsCoordinator = "ADULT_RESOURCES_COORDINATOR";
    protected const long GrantingUser = 990;

    protected sealed record PersonItem(long PersonId, string FullName);

    protected sealed record ChangeItem(
        string Status,
        PersonItem ChangedBy,
        DateTime ChangedAt,
        string? Reason
    );

    protected sealed record AdvisoryItem(
        long Id,
        long BookletId,
        PersonItem Leader,
        PersonItem Advisor,
        string LevelCode,
        string Status,
        DateTime RequestedAt,
        ChangeItem[] Changes
    );

    protected sealed record DeadlineRulesItem(
        int DeadlineMeeting,
        int? RoversDeadlineMeeting,
        int MeetingsPerCycle,
        int Cycles,
        int SecondSubmissionDays,
        int ThirdSubmissionYears
    );

    protected sealed record BookletItem(
        long Id,
        PersonItem Leader,
        string LevelCode,
        string LevelName,
        string Status,
        DateTime StartedAt,
        BranchItem? Branch,
        BranchItem? LeaderCurrentBranch,
        bool BranchUpdatePending,
        AdvisoryItem? Advisory,
        PersonItem? Reviewer,
        DeadlineRulesItem DeadlineRules,
        KeyDatesItem? KeyDates,
        NextSubmissionItem? NextSubmission,
        string? SubmissionBlocker,
        SubmissionSummaryItem[] Submissions
    );

    protected sealed record KeyDateItem(string Date, string Status, bool Overdue);

    protected sealed record KeyDatesItem(
        string StartDate,
        KeyDateItem CycleEnd,
        KeyDateItem SecondSubmission,
        KeyDateItem ThirdSubmission
    );

    protected sealed record NextSubmissionItem(int Number, int Version, bool Available);

    protected sealed record SubmissionSummaryItem(int Number, int Version, string Status);

    protected sealed record StartItem(
        bool CanStart,
        string? LevelCode,
        string? LevelName,
        string? BlockedReason
    );

    protected sealed record MyBookletsItem(StartItem Start, BookletItem[] Booklets);

    protected sealed record NotificationItem(string Type, string Text, string Link);

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO training_line (code, name)
                VALUES ('PJ', 'Programa de Jóvenes'), ('AE', 'Adultos en el Escultismo')
                ON CONFLICT (code) DO NOTHING;
            INSERT INTO training_level (id, code, name, training_line_id)
                SELECT l.id, l.code, l.name, line.id FROM training_line line,
                    (VALUES (951, 'IM I-II', 'Insignia de Madera I-II', 'PJ'),
                            (952, 'IM III', 'Insignia de Madera III', 'PJ'),
                            (953, 'ASESOR_PERSONAL_FORMACION', 'Asesor Personal de Formación', 'AE')
                    ) AS l(id, code, name, line_code)
                WHERE line.code = l.line_code;
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT p.id, p.ci, p.nombre, 'Ficticia', s.id FROM person_status s,
                    (VALUES (901, '9100901', 'Carla'), (902, '9100902', 'Dora'), (903, '9100903', 'Eva')
                    ) AS p(id, ci, nombre)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible)
                SELECT id, false FROM person WHERE id <> 903;
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT 990, 903, 'eva', 'eva@example.test', 'hash', id FROM user_status WHERE code = 'ACTIVE';
            """
        );
        foreach (var advisor in new[] { beto, Carla })
        {
            await GrantAsync(advisor, "IM III");
            await GrantAsync(advisor, "ASESOR_PERSONAL_FORMACION");
        }
        await GrantAsync(Dora, "ASESOR_PERSONAL_FORMACION");
    }

    protected Task GrantAsync(long personId, string levelCode) =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO scout_leader_training_level
                (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at)
            SELECT {personId}, id, 'MANUAL_REGISTRATION', DATE '2024-03-01', {GrantingUser}, now()
            FROM training_level WHERE code = {levelCode}
            """
        );

    protected Task SetBookletStatusAsync(long bookletId, string status) =>
        db.Database.ExecuteSqlAsync(
            $"""
            UPDATE booklet SET status = {status},
                closed_at = CASE WHEN {status} IN ('LEVEL_CONFIRMED', 'NOT_APPROVED') THEN now() END,
                closed_by_person_id = CASE WHEN {status} IN ('LEVEL_CONFIRMED', 'NOT_APPROVED') THEN leader_person_id END,
                closure_reason = CASE WHEN {status} = 'NOT_APPROVED' THEN 'Dato de prueba' END
            WHERE id = {bookletId}
            """
        );

    protected async Task<T> GetAsync<T>(string path)
    {
        using var response = await client.GetAsync(path);
        var result = await ReadAsync<T>(response, HttpStatusCode.OK);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return result;
    }

    protected static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode status)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, JsonSerializerOptions.Web)!;
    }

    /// <summary>Ana inicia su cuadernillo y le pide asesoría a <paramref name="advisorPersonId"/>.</summary>
    protected async Task<BookletItem> StartAsync(long advisorPersonId)
    {
        Authenticate(ana);
        using var response = await client.PostAsJsonAsync(MyBooklets, new { advisorPersonId });
        return await ReadAsync<BookletItem>(response, HttpStatusCode.Created);
    }

    protected async Task<AdvisoryItem> RequestAsync(long bookletId, long advisorPersonId)
    {
        Authenticate(ana);
        using var response = await client.PostAsJsonAsync(
            $"{Booklets}/{bookletId}/advisories",
            new { advisorPersonId }
        );
        return await ReadAsync<AdvisoryItem>(response, HttpStatusCode.Created);
    }

    protected Task<HttpResponseMessage> PostAsync(
        long advisoryId,
        string action,
        object? body = null
    )
    {
        var path = $"{Advisories}/{advisoryId}/{action}";
        return body is null ? client.PostAsync(path, null) : client.PostAsJsonAsync(path, body);
    }

    protected async Task<AdvisoryItem> ActAsync(
        long personId,
        long advisoryId,
        string action,
        object? body = null
    )
    {
        Authenticate(personId);
        using var response = await PostAsync(advisoryId, action, body);
        return await ReadAsync<AdvisoryItem>(response, HttpStatusCode.OK);
    }

    protected async Task<BookletItem> BookletAsync(long id)
    {
        Authenticate(ana);
        return await GetAsync<BookletItem>($"{Booklets}/{id}");
    }

    /// <summary>Notificaciones de la persona, la más antigua primero.</summary>
    protected async Task<NotificationItem[]> NotificationsAsync(long personId)
    {
        Authenticate(personId);
        var items = await GetAsync<NotificationItem[]>("/api/v1/me/notifications");
        return items.Reverse().ToArray();
    }
}
