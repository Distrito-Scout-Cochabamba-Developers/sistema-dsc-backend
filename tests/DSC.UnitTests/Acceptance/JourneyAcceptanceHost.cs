using System.Net;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Acceptance;

/// <summary>
/// Host de los recorridos con cuentas distintas. Ana es la dirigente; Beto, su asesor; Hugo, el revisor;
/// Iris, otra integrante de la Comisión Revisora; Eva, la Responsable de Formación Distrital.
/// </summary>
public abstract class JourneyAcceptanceHost(RequirementsPostgres postgres)
    : ApprovalAcceptanceHost(postgres)
{
    private const long AnaUser = 991;
    private readonly Dictionary<long, int> noticesSeen = [];

    protected long[] Everyone => [ana, beto, Hugo, Iris, Eva];

    /// <summary>Cada persona entra siempre con su propia cuenta y su rol.</summary>
    protected override void Authenticate(
        long? personId,
        string role = "SCOUT_LEADER",
        long userId = 1
    )
    {
        if (personId == ana)
            userId = AnaUser;
        else if (personId == beto)
            userId = 1;
        else if (personId == Eva)
            (role, userId) = (TrainingManager, GrantingUser);
        else
            userId = personId!.Value;
        base.Authenticate(personId, role, userId);
    }

    /// <summary>Crea las cuentas, forma la Comisión Revisora y pone a Ana en Lobatos.</summary>
    protected async Task GatherEveryoneAsync()
    {
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT {AnaUser}, {ana}, 'ana', 'ana@example.test', 'hash', id FROM user_status WHERE code = 'ACTIVE'
            """
        );
        await AppointManagerAsync();
        await EnrollAsync(Hugo);
        await EnrollAsync(Iris, "SCOUTS");
        await SetBranchAsync("CUBS");
        await IgnoreNoticesSoFarAsync();
    }

    protected async Task IgnoreNoticesSoFarAsync()
    {
        foreach (var personId in Everyone)
            noticesSeen[personId] = (await NotificationsAsync(personId)).Length;
    }

    /// <summary>Desde la última comprobación llegaron exactamente estos avisos, y a nadie más.</summary>
    protected async Task AssertNewNoticesAsync(
        params (long Person, string Type, string Link)[] expected
    )
    {
        foreach (var personId in Everyone)
        {
            var notices = await NotificationsAsync(personId);
            Assert.Equal(
                expected.Where(e => e.Person == personId),
                notices.Skip(noticesSeen[personId]).Select(n => (personId, n.Type, n.Link))
            );
            noticesSeen[personId] = notices.Length;
        }
    }

    protected static string LinkTo(SubmissionItem submission) =>
        $"/formacion/cuadernillo/{submission.BookletId}/envios?envio={submission.Id}";

    protected async Task AssertReadyForReviewAsync(SubmissionItem submission)
    {
        await AssertNewNoticesAsync(
            (ana, "SUBMISSION_MADE", LinkTo(submission)),
            (Hugo, "SUBMISSION_MADE", $"/formacion/revisiones/{submission.Id}")
        );
        await AssertPendingReviewAsync(submission.Id);
    }

    protected async Task AssertReviewFinishedAsync(SubmissionItem submission)
    {
        await AssertNewNoticesAsync(
            (ana, "REVIEW_FINISHED", LinkTo(submission)),
            (beto, "REVIEW_FINISHED", LinkTo(submission))
        );
        await AssertPendingReviewAsync(null);
    }

    protected async Task AssertPendingReviewAsync(long? submissionId)
    {
        var assignment = Assert.Single(await AssignmentsAsync(Hugo));
        Assert.Equal(
            ("ACCEPTED", submissionId),
            (assignment.Status, assignment.PendingSubmissionId)
        );
        Assert.Empty(await AssignmentsAsync(Iris));
    }

    /// <summary>Nadie más que <paramref name="readers"/> puede abrir el cuadernillo ni sus envíos.</summary>
    protected async Task AssertHiddenFromOthersAsync(long bookletId, long[] readers)
    {
        foreach (var personId in Everyone.Except(readers))
        {
            Authenticate(personId);
            foreach (var path in new[] { "", "/submissions" })
            {
                using var hidden = await client.GetAsync($"{Booklets}/{bookletId}{path}");
                Assert.Equal(HttpStatusCode.Forbidden, hidden.StatusCode);
            }
        }
    }
}
