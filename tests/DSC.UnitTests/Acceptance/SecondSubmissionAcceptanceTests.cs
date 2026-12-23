using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>Historia 5.5 (#153).</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL")]
public class SecondSubmissionAcceptanceTests(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: Segundo envío antes de tiempo")]
    public async Task Scenario1_TheSecondIsRejectedWhileTheFirstIsUnderReview()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        Authenticate(beto);

        using var response = await SubmitAsync(booklet.Id, number: 2);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, OutOfSequence);
        Assert.Equal(first.Id, Assert.Single(await SubmissionsAsync(booklet.Id, beto)).Id);
    }

    [Fact(DisplayName = "Escenario 2: Segundo envío")]
    public async Task Scenario2_TheSecondIsSavedAndTheReviewerIsNotified()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        await ReviewedAsync(first);

        var second = await SubmittedAsync(booklet.Id, number: 2);

        Assert.Equal(
            [(1, 1, "OBSERVED"), (2, 1, "UNDER_REVIEW")],
            (await SubmissionsAsync(booklet.Id, beto)).Select(s => (s.Number, s.Version, s.Status))
        );
        Assert.Equal(
            $"/formacion/revisiones/{second.Id}",
            Assert.Single(await NotificationsAsync(Hugo, "SUBMISSION_MADE")).Link
        );
    }

    [Fact(DisplayName = "Escenario 3: Reenvío")]
    public async Task Scenario3_TheResendIsVersionTwoAndVersionOneRemains()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        await ReviewedAsync(first);
        var original = await SubmittedAsync(booklet.Id, number: 2);
        await ReviewedAsync(original, text: "Corrige los objetivos.");

        var resent = await SubmittedAsync(booklet.Id, number: 2, version: 2);

        Assert.Equal((2, 2, "UNDER_REVIEW"), (resent.Number, resent.Version, resent.Status));
        var kept = Assert.Single(
            await SubmissionsAsync(booklet.Id, beto),
            s => (s.Number, s.Version) == (2, 1)
        );
        Assert.Equal(
            [null, "Corrige los objetivos."],
            kept.Files.Select(f => f.Observation).ToArray()
        );
        Assert.Equal(original.Files.Select(f => f.FileId), kept.Files.Select(f => f.FileId));
        Assert.Empty(
            kept.Files.Select(f => f.FileId).Intersect(resent.Files.Select(f => f.FileId))
        );
        foreach (var file in kept.Files)
        {
            using var download = await client.GetAsync($"/api/v1/files/{file.FileId}");
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        }
    }

    [Fact(DisplayName = "Escenario 4: Fuera de plazo")]
    public async Task Scenario4_AfterTheDeadlineTheSecondIsAllowedAndMarkedLate()
    {
        var (booklet, first) = await FirstUnderReviewAsync();
        await ReviewedAsync(first);
        // El límite es el 08/05/2027.
        now = new(2027, 5, 9, 15, 0, 0, TimeSpan.Zero);

        await SubmittedAsync(booklet.Id, number: 2);

        Assert.Equal(
            [false, true],
            (await SubmissionsAsync(booklet.Id, beto)).Select(s => s.IsLate)
        );
    }
}
