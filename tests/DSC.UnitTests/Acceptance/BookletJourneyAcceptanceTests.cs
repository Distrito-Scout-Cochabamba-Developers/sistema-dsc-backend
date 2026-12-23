using System.Net;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Acceptance;

/// <summary>
/// Un cuadernillo desde su inicio hasta la aprobación del segundo envío. Ana es la dirigente; Beto, su asesor;
/// Hugo, el revisor; Iris, otra integrante de la Comisión Revisora; Eva, la Responsable de Formación Distrital.
/// </summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 5")]
public class BookletJourneyAcceptanceTests(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    private const long AnaUser = 991;
    private readonly Dictionary<long, int> noticesSeen = [];
    private long bookletId;

    private sealed record Seen(int Number, int Version, string Status, string? Observation = null);

    private long[] Everyone => [ana, beto, Hugo, Iris, Eva];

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

    [Fact(DisplayName = "Recorrido: del inicio al tercer envío habilitado")]
    public async Task EachPersonSeesAndIsNotifiedOfWhatConcernsThem()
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
        foreach (var personId in Everyone)
            noticesSeen[personId] = (await NotificationsAsync(personId)).Length;

        // Inicio
        var started = await StartAsync(beto);
        bookletId = started.Id;
        var requestLink = $"/formacion/asesorias?solicitud={started.Advisory!.Id}";
        await AssertNewNoticesAsync((beto, "ADVISORY_REQUESTED", requestLink));
        await AssertSeenByAsync([ana, Eva], "AWAITING_ADVISOR", null, null);

        // Aceptación
        await ActAsync(beto, started.Advisory.Id, "accept");
        await AssertNewNoticesAsync((ana, "ADVISORY_ACCEPTED", "/formacion/cuadernillo"));
        await AssertSeenByAsync([ana, beto, Eva], "IN_PROGRESS", null, new(1, 1, true));

        // Primer envío
        var first = await SubmittedAsync(bookletId);
        var assignment = Assert.Single(await AssignmentsAsync(Hugo));
        Assert.Equal(("PENDING", first.Id), (assignment.Status, assignment.PendingSubmissionId));
        await AssertNewNoticesAsync(
            (ana, "SUBMISSION_MADE", LinkTo(first)),
            (Hugo, "REVIEW_ASSIGNED", $"/formacion/revisiones?asignacion={assignment.Id}")
        );
        await AssertSeenAsync(null, new Seen(1, 1, "UNDER_REVIEW"));

        // Asignación aceptada
        Assert.Equal("ACCEPTED", (await AnswerAsync(Hugo, "accept")).Status);
        await AssertNewNoticesAsync();
        await AssertPendingReviewAsync(first.Id);

        // Revisión observada
        now = now.AddDays(5);
        await ReviewedAsync(first, text: "Primera observación");
        await AssertReviewFinishedAsync(first);
        var firstSeen = new Seen(1, 1, "OBSERVED", "Primera observación");
        await AssertSeenAsync(new(2, 1, true), firstSeen);

        // Segundo envío, observado
        now = now.AddDays(30);
        var second = await SubmittedAsync(bookletId, number: 2);
        await AssertReadyForReviewAsync(second);
        await AssertSeenAsync(null, firstSeen, new(2, 1, "UNDER_REVIEW"));
        await ReviewedAsync(second, text: "Segunda observación");
        await AssertReviewFinishedAsync(second);
        var secondSeen = new Seen(2, 1, "OBSERVED", "Segunda observación");
        await AssertSeenAsync(new(2, 2, true), firstSeen, secondSeen);

        // Reenvío, aprobado
        now = now.AddDays(3);
        var resent = await SubmittedAsync(bookletId, number: 2, version: 2);
        await AssertReadyForReviewAsync(resent);
        await AssertSeenAsync(null, firstSeen, secondSeen, new(2, 2, "UNDER_REVIEW"));
        await ReviewedAsync(resent, "APPROVED");
        await AssertReviewFinishedAsync(resent);
        Seen[] all = [firstSeen, secondSeen, new(2, 2, "APPROVED")];
        await AssertSeenAsync(new(3, 1, false), all);

        // Tercer envío: habilitado en el proceso, todavía no disponible
        Authenticate(beto);
        using (var third = await SubmitAsync(bookletId, null, number: 3))
            await AssertProblemAsync(
                third,
                HttpStatusCode.Conflict,
                "urn:dsc:submission:third-not-available"
            );
        await AssertNewNoticesAsync();
        await AssertSeenAsync(new(3, 1, false), all);
    }

    private string LinkTo(SubmissionItem submission) =>
        $"/formacion/cuadernillo/{bookletId}/envios?envio={submission.Id}";

    private async Task AssertReadyForReviewAsync(SubmissionItem submission)
    {
        await AssertNewNoticesAsync(
            (ana, "SUBMISSION_MADE", LinkTo(submission)),
            (Hugo, "SUBMISSION_MADE", $"/formacion/revisiones/{submission.Id}")
        );
        await AssertPendingReviewAsync(submission.Id);
    }

    private async Task AssertReviewFinishedAsync(SubmissionItem submission)
    {
        await AssertNewNoticesAsync(
            (ana, "REVIEW_FINISHED", LinkTo(submission)),
            (beto, "REVIEW_FINISHED", LinkTo(submission))
        );
        await AssertPendingReviewAsync(null);
    }

    private async Task AssertPendingReviewAsync(long? submissionId)
    {
        var assignment = Assert.Single(await AssignmentsAsync(Hugo));
        Assert.Equal(
            ("ACCEPTED", submissionId),
            (assignment.Status, assignment.PendingSubmissionId)
        );
        Assert.Empty(await AssignmentsAsync(Iris));
    }

    /// <summary>Desde la última comprobación llegaron exactamente estos avisos, y a nadie más.</summary>
    private async Task AssertNewNoticesAsync(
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

    /// <summary>Con Hugo asignado, todos menos Iris ven lo mismo.</summary>
    private Task AssertSeenAsync(NextSubmissionItem? next, params Seen[] submissions) =>
        AssertSeenByAsync([ana, beto, Hugo, Eva], "IN_PROGRESS", Hugo, next, submissions);

    private async Task AssertSeenByAsync(
        long[] readers,
        string status,
        long? reviewer,
        NextSubmissionItem? next,
        params Seen[] submissions
    )
    {
        foreach (var personId in readers)
        {
            Authenticate(personId);
            var booklet = await GetAsync<BookletItem>($"{Booklets}/{bookletId}");
            Assert.Equal(
                (status, reviewer, next),
                (booklet.Status, booklet.Reviewer?.PersonId, booklet.NextSubmission)
            );
            Assert.Equal(
                submissions,
                (await SubmissionsAsync(bookletId, personId)).Select(s => new Seen(
                    s.Number,
                    s.Version,
                    s.Status,
                    s.Files.Single(f => f.Kind == "PROGRAM_CYCLE").Observation
                ))
            );
        }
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
