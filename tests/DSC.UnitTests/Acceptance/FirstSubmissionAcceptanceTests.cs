using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Mvc;

namespace DSC.UnitTests.Acceptance;

[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 4")]
public class FirstSubmissionAcceptanceTests(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: Envío correcto")]
    public async Task Scenario1_FirstSubmissionSetsDatesAssignsReviewerAndNotifiesBoth()
    {
        await EnrollAsync(Hugo);
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);
        var profile = await GetAsync<BookletItem>($"{Booklets}/{booklet.Id}");
        var submission = await SubmittedAsync(booklet.Id, profile.LeaderCurrentBranch!.Code);

        var saved = await BookletAsync(booklet.Id);
        Assert.Equal("CUBS", saved.Branch!.Code);
        Assert.Equal(
            new SubmissionSummaryItem(1, 1, "UNDER_REVIEW"),
            Assert.Single(saved.Submissions)
        );
        Assert.Equal(["BOOKLET", "PROGRAM_CYCLE"], submission.Files.Select(f => f.Kind));
        var dates = saved.KeyDates!;
        Assert.Equal("2027-01-30", dates.StartDate);
        Assert.Equal("2027-04-17", dates.CycleEnd.Date);
        Assert.Equal("2027-05-08", dates.SecondSubmission.Date);
        Assert.Equal("2028-01-30", dates.ThirdSubmission.Date);
        var notice = Assert.Single(await NotificationsAsync(ana, "SUBMISSION_MADE"));
        Assert.Equal(
            $"/formacion/cuadernillo/{booklet.Id}/envios?envio={submission.Id}",
            notice.Link
        );
        await AssertAssignedAsync(Hugo, submission);
    }

    [Fact(DisplayName = "Escenario 2: Falta el Excel")]
    public async Task Scenario2_MissingExcelIdentifiesProgramCycle()
    {
        var problem = await InvalidFilesAsync(HttpStatusCode.BadRequest, Pdf);
        Assert.Equal("urn:dsc:submission:missing-file", problem.Type);
        Assert.Contains("ciclo de programa", problem.Detail);
    }

    [Fact(DisplayName = "Escenario 3: Tipo inválido")]
    public async Task Scenario3_WordBookletIsRejected()
    {
        var word = new Part("booklet", "cuadernillo.docx", DocxType, DocxBytes);
        var problem = await InvalidFilesAsync(HttpStatusCode.BadRequest, word, Excel);
        Assert.Contains("Cuadernillo", problem.Detail);
    }

    [Fact(DisplayName = "Escenario 4: Archivo demasiado grande")]
    public async Task Scenario4_OneByteOverTheLimitReportsConfiguredSize()
    {
        var bytes = new byte[1024 * 1024 + 1];
        PdfBytes.CopyTo(bytes, 0);
        var problem = await InvalidFilesAsync(
            HttpStatusCode.RequestEntityTooLarge,
            Pdf with
            {
                Content = bytes,
            },
            Excel
        );
        Assert.Contains("1 MB", problem.Detail);
    }

    [Fact(DisplayName = "Escenario 5: Rama incorrecta")]
    public async Task Scenario5_CancellationRequestsProfileUpdateAndBlocksSubmission()
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);
        using var cancel = await client.PostAsJsonAsync(
            $"{Booklets}/{booklet.Id}/incorrect-branch",
            new { branchCode = "CUBS" }
        );
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        using var blocked = await SubmitAsync(booklet.Id);
        await AssertProblemAsync(
            blocked,
            HttpStatusCode.Conflict,
            "urn:dsc:submission:branch-update-pending"
        );
        var saved = await BookletAsync(booklet.Id);
        Assert.True(saved.BranchUpdatePending);
        Assert.Empty(saved.Submissions);
        var notice = Assert.Single(await NotificationsAsync(ana, "BRANCH_UPDATE_REQUESTED"));
        Assert.Equal("/perfil/historial", notice.Link);
    }

    [Fact(DisplayName = "Escenario 6: Sin vínculo")]
    public async Task Scenario6_PendingAdvisorCannotSubmit()
    {
        Authenticate(ana);
        await CreateAsync(Write("CUBS"));
        var booklet = await StartAsync(beto);
        await AssertCannotSubmitAsync(booklet.Id, beto);
    }

    [Fact(DisplayName = "Escenario 7: Envío por el dirigente")]
    public async Task Scenario7_LeaderCannotSubmitOwnBooklet()
    {
        var booklet = await AdvisedBookletAsync();
        await AssertCannotSubmitAsync(booklet.Id, ana);
    }

    private async Task AssertCannotSubmitAsync(long bookletId, long personId)
    {
        Authenticate(personId);
        using var response = await SubmitAsync(bookletId);
        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
        Assert.Empty((await BookletAsync(bookletId)).Submissions);
    }

    private async Task<ProblemDetails> InvalidFilesAsync(HttpStatusCode status, params Part[] parts)
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);
        using var response = await SubmitAsync(booklet.Id, parts: parts);
        var problem = await ReadAsync<ProblemDetails>(response, status);
        Assert.Empty((await BookletAsync(booklet.Id)).Submissions);
        return problem;
    }
}
