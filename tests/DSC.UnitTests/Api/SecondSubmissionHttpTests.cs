using System.Net;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>Historia 5.5 (#153): segundo envío y reenvíos tras revisiones reales.</summary>
[Collection("Training requirements PostgreSQL 5")]
public class SecondSubmissionHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    private const string OutOfSequence = "urn:dsc:submission:out-of-sequence";

    [Fact]
    public async Task Scenarios1And2_TheSecondWaitsForTheReviewAndNotifiesTheSameReviewer()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        // Una candidata sin carga no desplaza al revisor.
        await MemberAsync(Iris);
        Assert.Empty(await NotificationsAsync(Hugo, "SUBMISSION_MADE"));
        await AssertRejectedAsync(booklet.Id, 2, 1, OutOfSequence);

        await ReviewedAsync(first);
        var second = await SubmittedAsync(booklet.Id, number: 2);

        Assert.Equal((2, 1, "UNDER_REVIEW"), (second.Number, second.Version, second.Status));
        Assert.False(second.IsLate);
        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
        var ready = Assert.Single(await NotificationsAsync(Hugo, "SUBMISSION_MADE"));
        Assert.Equal($"/formacion/revisiones/{second.Id}", ready.Link);
        Assert.Empty(await NotificationsAsync(Iris));
        Assert.Equal(2, (await NotificationsAsync(ana, "SUBMISSION_MADE")).Length);
    }

    [Fact]
    public async Task Scenario3_ObservedSubmissionsAreResentKeepingEveryVersion()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        await ReviewedAsync(first);
        for (var version = 1; version <= 3; version++)
        {
            var sent = await SubmittedAsync(booklet.Id, number: 2, version: version);
            await AssertRejectedAsync(booklet.Id, 2, version + 1, OutOfSequence);
            await ReviewedAsync(sent, text: $"Observación {version}");
            Assert.Equal(
                new(2, version + 1, true),
                (await BookletAsync(booklet.Id)).NextSubmission
            );
        }
        await AssertRejectedAsync(booklet.Id, 2, 3, OutOfSequence);
        await AssertRejectedAsync(booklet.Id, 3, 1, OutOfSequence);
        await ReviewedAsync(await SubmittedAsync(booklet.Id, number: 2, version: 4), "APPROVED");

        Assert.Equal(new(3, 1, false), (await BookletAsync(booklet.Id)).NextSubmission);
        await AssertRejectedAsync(booklet.Id, 2, 5, OutOfSequence);
        await AssertRejectedAsync(booklet.Id, 3, 1, "urn:dsc:submission:third-not-available");
        Assert.Equal(4, (await NotificationsAsync(Hugo, "SUBMISSION_MADE")).Length);

        Authenticate(beto);
        var all = await GetAsync<SubmissionItem[]>($"{Booklets}/{booklet.Id}/submissions");
        Assert.Equal(
            ["Observación 1", "Observación 2", "Observación 3", null],
            all.Where(s => s.Number == 2)
                .Select(s => s.Files.Single(f => f.Kind == "PROGRAM_CYCLE").Observation)
        );
        Assert.Equal(10, all.SelectMany(s => s.Files).Select(f => f.FileId).Distinct().Count());
        // Las versiones anteriores siguen disponibles para descargar.
        foreach (var person in new[] { ana, beto, Hugo })
        {
            Authenticate(person);
            using var file = await client.GetAsync($"/api/v1/files/{all[1].Files[0].FileId}");
            Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        }
    }

    [Theory]
    [InlineData(8, false)]
    [InlineData(9, true)]
    public async Task Scenario4_TheSecondSubmissionIsAllowedAfterItsDateAndMarkedLate(
        int mayDay,
        bool isLate
    )
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        await ReviewedAsync(first);
        // 03:00 UTC del día siguiente: en Bolivia todavía es el día indicado; el límite es el 8 de mayo.
        now = new(2027, 5, mayDay + 1, 3, 0, 0, TimeSpan.Zero);

        Assert.Equal(isLate, (await SubmittedAsync(booklet.Id, number: 2)).IsLate);
        Assert.Equal(
            new KeyDateItem("2027-05-08", "MET", isLate),
            (await BookletAsync(booklet.Id)).KeyDates!.SecondSubmission
        );
    }

    [Fact]
    public async Task Scenario4_ALateResendDoesNotMakeAnOnTimeSecondSubmissionOverdue()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        await ReviewedAsync(first);
        now = new(2027, 5, 8, 15, 0, 0, TimeSpan.Zero);
        await ReviewedAsync(await SubmittedAsync(booklet.Id, number: 2));
        now = new(2027, 5, 9, 15, 0, 0, TimeSpan.Zero);
        await SubmittedAsync(booklet.Id, number: 2, version: 2);

        Authenticate(beto);
        var all = await GetAsync<SubmissionItem[]>($"{Booklets}/{booklet.Id}/submissions");
        Assert.Equal([false, true], all.Where(s => s.Number == 2).Select(s => s.IsLate));
        Assert.Equal(
            new KeyDateItem("2027-05-08", "MET", false),
            (await BookletAsync(booklet.Id)).KeyDates!.SecondSubmission
        );
    }

    [Fact]
    public async Task AReplacementReviewerWhoHasNotAcceptedIsNotifiedToo()
    {
        var hugo = await MemberAsync(Hugo);
        await MemberAsync(Iris, "SCOUTS");
        var booklet = await AdvisedBookletAsync();
        var first = await SubmittedAsync(booklet.Id);
        await AnswerAsync(Hugo, "accept");
        await ReviewedAsync(first);
        using (await RemoveAsync(hugo)) { }

        var second = await SubmittedAsync(booklet.Id, number: 2);

        Assert.Equal(
            $"/formacion/revisiones/{second.Id}",
            Assert.Single(await NotificationsAsync(Iris, "SUBMISSION_MADE")).Link
        );
        Assert.Empty(await NotificationsAsync(Hugo, "SUBMISSION_MADE"));
    }

    [Fact]
    public async Task OnlyAThirdSubmissionAlreadyMadeAllowsStartingTheNextLevel()
    {
        var (booklet, first) = await UnderReviewByHugoAsync();
        await ReviewedAsync(first);
        await ReviewedAsync(await SubmittedAsync(booklet.Id, number: 2), "APPROVED");
        Authenticate(ana);
        Assert.Equal(
            "THIRD_SUBMISSION_REQUIRED",
            (await GetAsync<MyBookletsItem>(MyBooklets)).Start.BlockedReason
        );

        // El tercer envío todavía no tiene endpoint (historia 6.1).
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO submission (booklet_id, number, version, status, submitted_at, submitted_by_person_id)
                VALUES ({booklet.Id}, 3, 1, 'UNDER_REVIEW', now(), {beto})
            """
        );

        Assert.True((await GetAsync<MyBookletsItem>(MyBooklets)).Start.CanStart);
    }

    private async Task AssertRejectedAsync(long bookletId, int number, int version, string type)
    {
        Authenticate(beto);
        using var response = await SubmitAsync(bookletId, null, number, version);
        await AssertProblemAsync(response, HttpStatusCode.Conflict, type);
    }
}
