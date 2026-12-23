using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 2")]
public class FirstSubmissionHttpTests(RequirementsPostgres postgres) : SubmissionHttpHost(postgres)
{
    [Fact]
    public async Task Submit_RegistersFilesFixesTheBranchCalculatesKeyDatesAndNotifies()
    {
        var booklet = await AdvisedBookletAsync();
        Assert.Equal(new NextSubmissionItem(1, 1, true), booklet.NextSubmission);
        Assert.Null(booklet.Branch);
        Assert.Null(booklet.KeyDates);

        Authenticate(beto);
        using var response = await SubmitAsync(
            booklet.Id,
            "CUBS",
            1,
            1,
            Pdf,
            Excel,
            new Part("attachments", "informe.docx", DocxType, DocxBytes),
            new Part("attachments", "entrevista.pdf", PdfType, PdfBytes)
        );
        var made = await ReadAsync<SubmissionItem>(response, HttpStatusCode.Created);

        Assert.Equal((booklet.Id, 1, 1), (made.BookletId, made.Number, made.Version));
        Assert.Equal(("UNDER_REVIEW", false), (made.Status, made.IsLate));
        Assert.Equal(
            (beto, "Beto Ficticia"),
            (made.SubmittedBy.PersonId, made.SubmittedBy.FullName)
        );
        Assert.Equal(
            [
                ("BOOKLET", "cuadernillo.pdf"),
                ("PROGRAM_CYCLE", "ciclo.xlsx"),
                ("ATTACHMENT", "informe.docx"),
                ("ATTACHMENT", "entrevista.pdf"),
            ],
            made.Files.Select(f => (f.Kind, f.Name))
        );
        Assert.Equal(PdfBytes.Length, made.Files[0].SizeBytes);
        Assert.Equal(4, StoredFiles);

        var after = await BookletAsync(booklet.Id);
        Assert.Equal("CUBS", after.Branch!.Code);
        Assert.Null(after.NextSubmission);
        Assert.Equal([new SubmissionSummaryItem(1, 1, "UNDER_REVIEW")], after.Submissions);
        Assert.Equal(
            new KeyDatesItem(
                "2027-01-30",
                new KeyDateItem("2027-04-17", "UPCOMING", false),
                new KeyDateItem("2027-05-08", "UPCOMING", false),
                new KeyDateItem("2028-01-30", "UPCOMING", false)
            ),
            after.KeyDates
        );

        var notification = Assert.Single(
            await NotificationsAsync(ana),
            n => n.Type == "SUBMISSION_MADE"
        );
        Assert.Contains("Beto Ficticia", notification.Text);
        Assert.Equal(
            $"/formacion/cuadernillo/{booklet.Id}/envios?envio={made.Id}",
            notification.Link
        );
    }

    [Fact]
    public async Task TheConfirmedBranchStaysFixedWhenTheLeaderChangesBranch()
    {
        var booklet = await AdvisedBookletAsync("ROVERS");
        await SubmittedAsync(booklet.Id, "ROVERS");

        await SetBranchAsync("CUBS");

        var after = await BookletAsync(booklet.Id);
        Assert.Equal(("ROVERS", "CUBS"), (after.Branch!.Code, after.LeaderCurrentBranch!.Code));
        Assert.Equal(8, after.DeadlineRules.DeadlineMeeting);
        Assert.Equal("2027-01-16", after.KeyDates!.StartDate);
        Assert.Equal("2027-04-24", after.KeyDates.SecondSubmission.Date);
    }

    [Fact]
    public async Task KeyDatesOfTheThirdLevelCoverTwoCycles()
    {
        await GrantAsync(ana, "IM I-II");
        var booklet = await AdvisedBookletAsync();

        await SubmittedAsync(booklet.Id);

        var dates = (await BookletAsync(booklet.Id)).KeyDates!;
        Assert.Equal(("2026-11-07", "2027-04-17"), (dates.StartDate, dates.CycleEnd.Date));
        Assert.Equal("2027-05-08", dates.SecondSubmission.Date);
        Assert.Equal("2027-11-07", dates.ThirdSubmission.Date);
    }

    [Fact]
    public async Task OnlyTheAcceptedAdvisorSubmits()
    {
        await SetBranchAsync("CUBS");
        var booklet = await StartAsync(beto);
        await AssertForbiddenAsync(beto);
        await ActAsync(beto, booklet.Advisory!.Id, "accept");

        await AssertForbiddenAsync(ana);
        await AssertForbiddenAsync(Carla);
        await AssertForbiddenAsync(Eva, TrainingManager);
        await ActAsync(ana, booklet.Advisory.Id, "terminate");
        await AssertForbiddenAsync(beto);

        using var unknown = await SubmitAsync(999);
        await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "urn:dsc:booklet:not-found");
        await AssertNothingStoredAsync();

        async Task AssertForbiddenAsync(long personId, string role = "SCOUT_LEADER")
        {
            Authenticate(personId, role);
            using var response = await SubmitAsync(booklet.Id);
            await AssertProblemAsync(
                response,
                HttpStatusCode.Forbidden,
                "urn:dsc:authorization:forbidden"
            );
        }
    }

    [Fact]
    public async Task TwoSimultaneousFirstSubmissionsRegisterOnlyOne()
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => SubmitAsync(booklet.Id))
        );

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var rejected in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            await AssertProblemAsync(
                rejected,
                HttpStatusCode.Conflict,
                "urn:dsc:submission:out-of-sequence"
            );
        Assert.Equal(1, await ScalarAsync("SELECT count(*) AS \"Value\" FROM submission"));
        Assert.Equal(2, await ScalarAsync("SELECT count(*) AS \"Value\" FROM file"));
        Assert.Equal(2, StoredFiles);
        Assert.Single(await NotificationsAsync(ana), n => n.Type == "SUBMISSION_MADE");
        foreach (var response in responses)
            response.Dispose();
    }
}
