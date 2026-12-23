using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>Historia 5.4 (#71).</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 4")]
public class SubmissionReviewAcceptanceTests(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: Primer envío")]
    public async Task Scenario1_FirstSubmissionCanOnlyBeObservedAndEnablesTheSecond()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        Authenticate(Hugo);
        using (var approval = await ReviewAsync(first.Id, "APPROVED"))
            await AssertProblemAsync(
                approval,
                HttpStatusCode.BadRequest,
                "urn:dsc:submission:first-cannot-be-approved"
            );
        await AssertStillUnderReviewAsync(booklet.Id);

        Assert.Equal("OBSERVED", (await ReviewedAsync(first)).Status);

        Assert.Equal(new(2, 1, true), (await BookletAsync(booklet.Id)).NextSubmission);
    }

    [Fact(DisplayName = "Escenario 2: Aprobación del segundo envío")]
    public async Task Scenario2_ApprovingTheSecondEnablesTheThirdAndNotifiesBoth()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        await ReviewedAsync(first);
        var second = await SubmittedAsync(booklet.Id, number: 2);

        Assert.Equal("APPROVED", (await ReviewedAsync(second, "APPROVED")).Status);

        // Habilitado en el proceso; su pantalla y su endpoint llegan con la historia 6.1.
        Assert.Equal(new(3, 1, false), (await BookletAsync(booklet.Id)).NextSubmission);
        foreach (var personId in new[] { ana, beto })
            Assert.Single(
                await NotificationsAsync(personId, "REVIEW_FINISHED"),
                n => n.Link == $"/formacion/cuadernillo/{booklet.Id}/envios?envio={second.Id}"
            );
    }

    [Fact(DisplayName = "Escenario 3: Observado sin observaciones")]
    public async Task Scenario3_ObservedWithoutObservationsIsRejected()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        Authenticate(Hugo);

        using var response = await ReviewAsync(first.Id, "OBSERVED");

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:submission:observation-required"
        );
        await AssertStillUnderReviewAsync(booklet.Id);
    }

    [Fact(DisplayName = "Escenario 4: Revisor no asignado")]
    public async Task Scenario4_AnotherCommissionMemberCannotReview()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        await EnrollAsync(Iris);
        Authenticate(Iris);

        using var response = await ReviewAsync(first.Id, "OBSERVED", (ExcelOf(first), "Texto"));

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
        await AssertStillUnderReviewAsync(booklet.Id);
    }

    [Fact(DisplayName = "Escenario 5: Plazo vencido")]
    public async Task Scenario5_FifteenDaysLaterReviewerAndManagerAreAlerted()
    {
        const string overdue = "REVIEW_OVERDUE";
        await AppointManagerAsync();
        var (booklet, first) = await FirstUnderReviewAsync();
        await RunDailyAlertsAsync(new(2027, 3, 20));
        Assert.Empty(await NotificationsAsync(Hugo, overdue));
        Assert.Empty(await NotificationsAsync(Eva, overdue));

        await RunDailyAlertsAsync(new(2027, 3, 21));

        Assert.Equal(
            $"/formacion/revisiones/{first.Id}",
            Assert.Single(await NotificationsAsync(Hugo, overdue)).Link
        );
        Assert.Equal(
            $"/formacion/cuadernillo/{booklet.Id}/envios?envio={first.Id}",
            Assert.Single(await NotificationsAsync(Eva, overdue)).Link
        );
    }

    [Fact(DisplayName = "Escenario 6: Observaciones visibles")]
    public async Task Scenario6_ObservationsAreShownOnTheirFile()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        await ReviewedAsync(first, text: "Falta evaluar el ciclo.");

        foreach (
            var (personId, role) in new[]
            {
                (beto, "SCOUT_LEADER"),
                (ana, "SCOUT_LEADER"),
                (Eva, TrainingManager),
            }
        )
        {
            var seen = Assert.Single(await SubmissionsAsync(booklet.Id, personId, role));
            Assert.Equal("OBSERVED", seen.Review!.Result);
            Assert.Equal(
                [("BOOKLET", null), ("PROGRAM_CYCLE", "Falta evaluar el ciclo.")],
                seen.Files.Select(f => (f.Kind, f.Observation))
            );
        }
    }

    private async Task AssertStillUnderReviewAsync(long bookletId)
    {
        var submission = Assert.Single(await SubmissionsAsync(bookletId, ana));
        Assert.Equal(("UNDER_REVIEW", null), (submission.Status, submission.Review));
        Assert.Empty(await NotificationsAsync(ana, "REVIEW_FINISHED"));
    }
}
