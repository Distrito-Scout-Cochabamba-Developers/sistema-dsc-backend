using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Api;

/// <summary>#310 / Historia 6.3: detalle completo del cuadernillo para supervisión.</summary>
[Collection("Training requirements PostgreSQL 3")]
public class BookletDetailHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    private const long Manager = 951;
    private const long Coordinator = 952;
    private const long Secretary = 953;
    private const long Admin = 954;

    private sealed record ReviewAssignmentChangeItem(
        string Status,
        PersonItem? ChangedBy,
        DateTime ChangedAt,
        string? Reason
    );

    private sealed record BookletReviewAssignmentItem(
        long Id,
        PersonItem Reviewer,
        string Status,
        DateTime AssignedAt,
        ReviewAssignmentChangeItem[] Changes
    );

    private sealed record BookletDetailResponse(
        BookletItem Booklet,
        SubmissionItem[] Submissions,
        AdvisoryItem[] Advisories,
        BookletReviewAssignmentItem[] ReviewAssignments
    );

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await RoleHolderAsync(Manager, TrainingManager);
        await RoleHolderAsync(Coordinator, AdultsCoordinator);
        await RoleHolderAsync(Secretary, "DISTRICT_SECRETARY");
        await RoleHolderAsync(Admin, "ADMIN");
    }

    [Fact]
    public async Task Detail_ReturnsBookletSubmissionsAdvisoriesAndReviewAssignmentsHistory()
    {
        await MemberAsync(Hugo, branchCode: "CUBS");
        await MemberAsync(Iris, branchCode: "SCOUTS");
        await SetBranchAsync("CUBS");

        // Historial de asesorías: Carla rechaza, Beto acepta y termina con motivo, Beto vuelve a aceptar.
        var started = await StartAsync(Carla);
        await ActAsync(Carla, started.Advisory!.Id, "reject");
        var secondAdvisory = await RequestAsync(started.Id, beto);
        await ActAsync(beto, secondAdvisory.Id, "accept");
        await ActAsync(
            ana,
            secondAdvisory.Id,
            "terminate",
            new { reason = "Cambio temporal de horario" }
        );
        var thirdAdvisory = await RequestAsync(started.Id, beto);
        await ActAsync(beto, thirdAdvisory.Id, "accept");

        // Primer envío: se asigna a Hugo, Hugo rechaza -> pasa a Iris, Iris acepta y observa.
        var first = await SubmittedAsync(started.Id, "CUBS", number: 1, version: 1);
        await AnswerAsync(Hugo, "reject");
        await AnswerAsync(Iris, "accept");

        Authenticate(Iris);
        using (
            var review1 = await ReviewAsync(
                first.Id,
                "OBSERVED",
                (ExcelOf(first), "Ajustar cronograma del ciclo.")
            )
        )
            Assert.Equal(HttpStatusCode.OK, review1.StatusCode);

        // Segundo envío v1 (observado) y v2 (aprobado).
        var secondV1 = await SubmittedAsync(started.Id, "CUBS", number: 2, version: 1);
        Authenticate(Iris);
        using (
            var review2v1 = await ReviewAsync(
                secondV1.Id,
                "OBSERVED",
                (ExcelOf(secondV1), "Completar evaluación final.")
            )
        )
            Assert.Equal(HttpStatusCode.OK, review2v1.StatusCode);

        var secondV2 = await SubmittedAsync(started.Id, "CUBS", number: 2, version: 2);
        Authenticate(Iris);
        using (var review2v2 = await ReviewAsync(secondV2.Id, "APPROVED"))
            Assert.Equal(HttpStatusCode.OK, review2v2.StatusCode);

        Authenticate(Manager, TrainingManager);
        var detail = await GetAsync<BookletDetailResponse>($"{Booklets}/{started.Id}/detail");

        Assert.Equal(started.Id, detail.Booklet.Id);
        Assert.Equal(ana, detail.Booklet.Leader.PersonId);
        Assert.Equal("CUBS", detail.Booklet.Branch?.Code);
        Assert.Equal(Iris, detail.Booklet.Reviewer?.PersonId);
        Assert.NotNull(detail.Booklet.KeyDates);

        // Envíos con versiones, observaciones y revisiones en orden.
        Assert.Equal(3, detail.Submissions.Length);
        Assert.Equal(
            [(1, 1, "OBSERVED"), (2, 1, "OBSERVED"), (2, 2, "APPROVED")],
            detail.Submissions.Select(s => (s.Number, s.Version, s.Status))
        );
        Assert.Equal(
            "Ajustar cronograma del ciclo.",
            detail.Submissions[0].Files.Single(f => f.Kind == "PROGRAM_CYCLE").Observation
        );
        Assert.Equal(Iris, detail.Submissions[0].Review?.Reviewer.PersonId);
        Assert.Equal(
            "Completar evaluación final.",
            detail.Submissions[1].Files.Single(f => f.Kind == "PROGRAM_CYCLE").Observation
        );
        Assert.Equal("APPROVED", detail.Submissions[2].Review?.Result);

        // Vínculos de asesoría en orden cronológico con sus cambios y motivos.
        Assert.Equal(3, detail.Advisories.Length);
        Assert.Equal(
            ["REJECTED", "TERMINATED", "ACCEPTED"],
            detail.Advisories.Select(a => a.Status)
        );
        Assert.Equal("Cambio temporal de horario", detail.Advisories[1].Changes.Last().Reason);

        // Asignaciones de revisor con historial y actores (sistema = null, revisor = persona).
        Assert.Equal(2, detail.ReviewAssignments.Length);
        var hugoAssignment = detail.ReviewAssignments[0];
        Assert.Equal(Hugo, hugoAssignment.Reviewer.PersonId);
        Assert.Equal("REJECTED", hugoAssignment.Status);
        Assert.Equal(2, hugoAssignment.Changes.Length);
        Assert.Equal("PENDING", hugoAssignment.Changes[0].Status);
        Assert.Null(hugoAssignment.Changes[0].ChangedBy);
        Assert.Null(hugoAssignment.Changes[0].Reason);
        Assert.Equal("REJECTED", hugoAssignment.Changes[1].Status);
        Assert.Equal(Hugo, hugoAssignment.Changes[1].ChangedBy?.PersonId);
        Assert.Null(hugoAssignment.Changes[1].Reason);

        var irisAssignment = detail.ReviewAssignments[1];
        Assert.Equal(Iris, irisAssignment.Reviewer.PersonId);
        Assert.Equal("ACCEPTED", irisAssignment.Status);
        Assert.Equal(2, irisAssignment.Changes.Length);
        Assert.Equal("PENDING", irisAssignment.Changes[0].Status);
        Assert.Null(irisAssignment.Changes[0].ChangedBy);
        Assert.Equal("ACCEPTED", irisAssignment.Changes[1].Status);
        Assert.Equal(Iris, irisAssignment.Changes[1].ChangedBy?.PersonId);
    }

    [Fact]
    public async Task Detail_WithoutFirstSubmissionAndNotFound_WorkAsExpected()
    {
        var booklet = await StartAsync(beto);

        Authenticate(Manager, TrainingManager);
        var detail = await GetAsync<BookletDetailResponse>($"{Booklets}/{booklet.Id}/detail");

        Assert.Equal(booklet.Id, detail.Booklet.Id);
        Assert.Null(detail.Booklet.Branch);
        Assert.Null(detail.Booklet.KeyDates);
        Assert.Null(detail.Booklet.Reviewer);
        Assert.Empty(detail.Submissions);
        Assert.Empty(detail.ReviewAssignments);
        var advisory = Assert.Single(detail.Advisories);
        Assert.Equal("REQUESTED", advisory.Status);
        Assert.Single(advisory.Changes);

        using var notFound = await client.GetAsync($"{Booklets}/999999/detail");
        await AssertProblemAsync(notFound, HttpStatusCode.NotFound, "urn:dsc:booklet:not-found");
    }

    [Fact]
    public async Task Authorization_AllowsSupervisionAndForbidsOtherRoles()
    {
        var (booklet, _) = await UnderReviewByHugoAsync();
        var path = $"{Booklets}/{booklet.Id}/detail";

        // Sin autenticar -> 401.
        client.DefaultRequestHeaders.Authorization = null;
        using (var unauth = await client.GetAsync(path))
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

        // Dirigente, asesor, revisor, Secretaría Distrital y ADMIN -> 403.
        foreach (
            var (personId, role) in new (long, string)[]
            {
                (ana, "SCOUT_LEADER"),
                (beto, "SCOUT_LEADER"),
                (Hugo, "SCOUT_LEADER"),
                (Secretary, "DISTRICT_SECRETARY"),
                (Admin, "ADMIN"),
            }
        )
        {
            Authenticate(personId, role);
            using var forbidden = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        // Responsable de Formación Distrital y Coordinador de Adultos en el Escultismo -> 200.
        Authenticate(Manager, TrainingManager);
        var byManager = await GetAsync<BookletDetailResponse>(path);
        Assert.Equal(booklet.Id, byManager.Booklet.Id);

        Authenticate(Coordinator, AdultsCoordinator);
        var byCoordinator = await GetAsync<BookletDetailResponse>(path);
        Assert.Equal(booklet.Id, byCoordinator.Booklet.Id);
    }
}
