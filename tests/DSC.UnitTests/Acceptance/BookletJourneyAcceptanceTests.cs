using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>Un cuadernillo desde su inicio hasta el tercer envío.</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 5")]
public class BookletJourneyAcceptanceTests(RequirementsPostgres postgres)
    : JourneyAcceptanceHost(postgres)
{
    private long bookletId;

    private sealed record Seen(int Number, int Version, string Status, string? Observation = null);

    [Fact(DisplayName = "Recorrido: del inicio al tercer envío")]
    public async Task EachPersonSeesAndIsNotifiedOfWhatConcernsThem()
    {
        await GatherEveryoneAsync();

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
        await AssertSeenAsync(new(3, 1, true), all);

        // Tercer envío, sin módulos: el cotejo no lo bloquea
        now = now.AddDays(30);
        var third = await SubmittedAsync(bookletId, number: 3);
        await AssertReadyForReviewAsync(third);
        await AssertSeenAsync(null, [.. all, new(3, 1, "UNDER_REVIEW")]);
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
        await AssertHiddenFromOthersAsync(bookletId, readers);
    }
}
