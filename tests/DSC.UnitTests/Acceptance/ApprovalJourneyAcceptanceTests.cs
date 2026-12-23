using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>Del tercer envío de IM I-II, que al principio no cumple, al inicio de IM III.</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 4")]
public class ApprovalJourneyAcceptanceTests(RequirementsPostgres postgres)
    : JourneyAcceptanceHost(postgres)
{
    private long bookletId;

    private sealed record Seen(
        int Version,
        string Status,
        bool? MeetsRequirement,
        string Modules,
        string? Observation = null
    );

    [Fact(DisplayName = "Recorrido: del tercer envío al inicio de IM III")]
    public async Task EachPersonSeesAndIsNotifiedUntilTheNextLevelStarts()
    {
        const string missing = "Falta un módulo voluntario.";
        await GatherEveryoneAsync();
        await RegisterModuleAsync(legal);
        await RegisterModuleAsync(auxilios);
        bookletId = (await AdvisedBookletAsync(branchCode: null)).Id;
        var first = await SubmittedAsync(bookletId);
        await AnswerAsync(Hugo, "accept");
        await ApproveSecondAsync(first);
        await IgnoreNoticesSoFarAsync();
        await AssertUnderReviewStageAsync(new(3, 1, true));

        // Tercer envío, que no cumple
        var third = await ThirdAsync(bookletId, 1, legal, auxilios);
        await AssertReadyForReviewAsync(third);
        await AssertUnderReviewStageAsync(
            null,
            new Seen(1, "UNDER_REVIEW", false, "Auxilios, Legal")
        );
        Assert.Empty(await PendingAsync());

        // Observado
        now = now.AddDays(5);
        await ReviewedAsync(third, text: missing);
        await AssertReviewFinishedAsync(third);
        var observed = new Seen(1, "OBSERVED", false, "Auxilios, Legal", missing);
        await AssertUnderReviewStageAsync(new(3, 2, true), observed);

        // Ana aprueba dos voluntarios y Beto reenvía con uno
        await RegisterModuleAsync(tierra);
        await RegisterModuleAsync(equipos);
        await AssertNewNoticesAsync();
        Assert.Equal([legal, auxilios, tierra, equipos], IdsOf(await PresentableAsync(bookletId)));
        now = now.AddDays(5);
        var resent = await ThirdAsync(bookletId, 2, legal, auxilios, tierra);
        await AssertReadyForReviewAsync(resent);
        await AssertUnderReviewStageAsync(
            null,
            observed,
            new(2, "UNDER_REVIEW", true, "Auxilios, Legal, Tierra")
        );

        // Aprobado
        await ReviewedAsync(resent, "APPROVED");
        await AssertReviewFinishedAsync(resent);
        Seen[] all = [observed, new(2, "APPROVED", true, "Auxilios, Legal, Tierra")];
        await AssertSeenByAsync(
            [ana, beto, Hugo, Eva],
            "THIRD_SUBMISSION_APPROVED",
            Hugo,
            null,
            all
        );
        var pending = Assert.Single(await PendingAsync());
        Assert.Equal((bookletId, ana), (pending.BookletId, pending.Leader.PersonId));
        Assert.True(pending.ModuleCheck.MeetsRequirement);
        Assert.Equal([legal, auxilios, tierra], IdsOf(pending.ModuleCheck));
        Assert.Empty(await LevelsAsync(ana));

        // Confirmación: Hugo sigue figurando como revisor, sin nada pendiente
        now = now.AddDays(5);
        await DecideAsync((bookletId, "CONFIRM"));
        await AssertNewNoticesAsync(
            (ana, "LEVEL_GRANTED", "/formacion/cuadernillo"),
            (beto, "LEVEL_GRANTED", "/formacion/asesorias")
        );
        await AssertSeenByAsync([ana, beto, Hugo, Eva], "LEVEL_CONFIRMED", Hugo, null, all);
        await AssertPendingReviewAsync(null);
        Assert.Empty(await PendingAsync());
        var level = Assert.Single(await LevelsAsync(ana));
        Assert.Equal(
            ("IM I-II", "2027-03-21", "LEVEL_CONFIRMATION", Eva),
            (level.LevelCode, level.GrantedOn, level.Origin, level.GrantedBy.PersonId)
        );

        // Inicio de IM III
        var next = await StartAsync(beto);
        bookletId = next.Id;
        Assert.Equal("IM III", next.LevelCode);
        await AssertNewNoticesAsync(
            (beto, "ADVISORY_REQUESTED", $"/formacion/asesorias?solicitud={next.Advisory!.Id}")
        );
        await AssertSeenByAsync([ana, Eva], "AWAITING_ADVISOR", null, null);
        await ActAsync(beto, next.Advisory.Id, "accept");
        await AssertNewNoticesAsync((ana, "ADVISORY_ACCEPTED", "/formacion/cuadernillo"));
        await AssertSeenByAsync([ana, beto, Eva], "IN_PROGRESS", null, new(1, 1, true));

        // Tierra quedó usado; los obligatorios y el voluntario no presentado siguen disponibles
        await AssertPresentableForNextLevelAsync();
    }

    private async Task AssertPresentableForNextLevelAsync()
    {
        var path = $"{Booklets}/{bookletId}/presentable-modules";
        foreach (var personId in new[] { beto, Eva })
        {
            Authenticate(personId);
            var check = await GetAsync<ModuleCheckItem>(path);
            Assert.Equal("IM III", check.LevelCode);
            Assert.Equal(
                [("Auxilios", "MANDATORY"), ("Equipos", "VOLUNTARY"), ("Legal", "MANDATORY")],
                check.Modules.OrderBy(m => m.Name).Select(m => (m.Name, m.Kind))
            );
            Assert.True(check.MeetsRequirement);
        }
        foreach (var personId in new[] { ana, Hugo, Iris })
        {
            Authenticate(personId);
            using var forbidden = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }
    }

    /// <summary>Mientras Hugo revisa, todos menos Iris ven lo mismo.</summary>
    private Task AssertUnderReviewStageAsync(NextSubmissionItem? next, params Seen[] thirds) =>
        AssertSeenByAsync([ana, beto, Hugo, Eva], "IN_PROGRESS", Hugo, next, thirds);

    private async Task AssertSeenByAsync(
        long[] readers,
        string status,
        long? reviewer,
        NextSubmissionItem? next,
        params Seen[] thirds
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
                thirds,
                (await SubmissionsAsync(bookletId, personId))
                    .Where(s => s.Number == 3)
                    .Select(s => new Seen(
                        s.Version,
                        s.Status,
                        s.ModuleCheck!.MeetsRequirement,
                        string.Join(", ", s.ModuleCheck.Modules.Select(m => m.Name).Order()),
                        s.Files.Single(f => f.Kind == "PROGRAM_CYCLE").Observation
                    ))
            );
        }
        await AssertHiddenFromOthersAsync(bookletId, readers);
    }
}
