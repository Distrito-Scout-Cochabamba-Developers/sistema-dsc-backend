using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 5")]
public class SubmissionSequenceHttpTests(RequirementsPostgres postgres)
    : SubmissionHttpHost(postgres)
{
    private const string OutOfSequence = "urn:dsc:submission:out-of-sequence";

    [Fact]
    public async Task WithoutACurrentBranchNeitherSubmitsNorRejectsTheBranch()
    {
        var booklet = await AdvisedBookletAsync(branchCode: null);
        Authenticate(beto);

        using var submitted = await SubmitAsync(booklet.Id);
        using var rejected = await RejectBranchAsync(booklet.Id);

        foreach (var response in new[] { submitted, rejected })
            await AssertProblemAsync(
                response,
                HttpStatusCode.Conflict,
                "urn:dsc:submission:leader-without-branch"
            );
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task TheAdvisorMustConfirmTheCurrentBranch()
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);

        using var missing = await SubmitAsync(booklet.Id, branch: null);
        await AssertProblemAsync(missing, HttpStatusCode.BadRequest, null);
        using var other = await SubmitAsync(booklet.Id, "ROVERS");
        await AssertProblemAsync(
            other,
            HttpStatusCode.Conflict,
            "urn:dsc:submission:branch-mismatch"
        );
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task IncorrectBranch_NotifiesTheLeaderAndBlocksUntilTheBranchChanges()
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);

        // Repetirlo sobre la misma rama no vuelve a avisar.
        foreach (var _ in Enumerable.Range(0, 2))
        {
            using var response = await RejectBranchAsync(booklet.Id);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
        using (var blocked = await SubmitAsync(booklet.Id))
            await AssertProblemAsync(
                blocked,
                HttpStatusCode.Conflict,
                "urn:dsc:submission:branch-update-pending"
            );
        await AssertNothingStoredAsync();
        Assert.True((await BookletAsync(booklet.Id)).BranchUpdatePending);
        var notification = Assert.Single(
            await NotificationsAsync(ana),
            n => n.Type == "BRANCH_UPDATE_REQUESTED"
        );
        Assert.Equal("/perfil/historial", notification.Link);
        Assert.Contains("Beto Ficticia", notification.Text);

        await SetBranchAsync("ROVERS");
        Assert.False((await BookletAsync(booklet.Id)).BranchUpdatePending);

        // Una segunda rama incorrecta es otro aviso.
        now = now.AddDays(1);
        Authenticate(beto);
        using (var again = await RejectBranchAsync(booklet.Id, "ROVERS"))
            Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(
            2,
            (await NotificationsAsync(ana)).Count(n => n.Type == "BRANCH_UPDATE_REQUESTED")
        );

        await SetBranchAsync("SCOUTS");
        await SubmittedAsync(booklet.Id, "SCOUTS");
        await SetBranchAsync("ROVERS");
        Assert.False((await BookletAsync(booklet.Id)).BranchUpdatePending);
    }

    [Fact]
    public async Task IncorrectBranch_OnADifferentBranchThanTheAdvisorSawChangesNothing()
    {
        var booklet = await AdvisedBookletAsync();
        await SetBranchAsync("ROVERS");
        Authenticate(beto);

        using var stale = await RejectBranchAsync(booklet.Id, "CUBS");
        using var missing = await RejectBranchAsync(booklet.Id, null);

        await AssertProblemAsync(
            stale,
            HttpStatusCode.Conflict,
            "urn:dsc:submission:branch-mismatch"
        );
        await AssertProblemAsync(missing, HttpStatusCode.BadRequest, null);
        Assert.False((await BookletAsync(booklet.Id)).BranchUpdatePending);
        Assert.DoesNotContain(
            await NotificationsAsync(ana),
            n => n.Type == "BRANCH_UPDATE_REQUESTED"
        );
    }

    [Fact]
    public async Task IncorrectBranch_IsOnlyForTheAcceptedAdvisorBeforeTheFirstSubmission()
    {
        var booklet = await AdvisedBookletAsync();
        foreach (var outsider in new[] { ana, Carla })
        {
            Authenticate(outsider);
            using var forbidden = await RejectBranchAsync(booklet.Id);
            await AssertProblemAsync(
                forbidden,
                HttpStatusCode.Forbidden,
                "urn:dsc:authorization:forbidden"
            );
        }
        using (var unknown = await RejectBranchAsync(999))
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "urn:dsc:booklet:not-found");

        await SubmittedAsync(booklet.Id);
        using var late = await RejectBranchAsync(booklet.Id);
        await AssertProblemAsync(
            late,
            HttpStatusCode.Conflict,
            "urn:dsc:submission:branch-already-confirmed"
        );
    }

    [Fact]
    public async Task TheExpectedSubmissionMustBeTheNextOne()
    {
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);
        await AssertRejectedAsync(null, 1, HttpStatusCode.BadRequest, null);
        await AssertRejectedAsync(1, null, HttpStatusCode.BadRequest, null);
        await AssertRejectedAsync(1, 2, HttpStatusCode.Conflict, OutOfSequence);
        await AssertRejectedAsync(2, 1, HttpStatusCode.Conflict, OutOfSequence);
        await AssertRejectedAsync(3, 1, HttpStatusCode.Conflict, OutOfSequence);
        await AssertNothingStoredAsync();

        await SubmittedAsync(booklet.Id);
        await AssertRejectedAsync(1, 1, HttpStatusCode.Conflict, OutOfSequence);
        await AssertRejectedAsync(2, 1, HttpStatusCode.Conflict, OutOfSequence);

        async Task AssertRejectedAsync(
            int? number,
            int? version,
            HttpStatusCode status,
            string? type
        )
        {
            using var response = await SubmitAsync(booklet.Id, "CUBS", number, version);
            await AssertProblemAsync(response, status, type);
        }
    }

    [Fact]
    public async Task ReviewsMoveTheSequenceUpToTheThirdSubmission()
    {
        var booklet = await AdvisedBookletAsync();
        await SubmittedAsync(booklet.Id);
        await SetSubmissionStatusAsync("OBSERVED");
        Assert.Equal(new(2, 1, true), (await BookletAsync(booklet.Id)).NextSubmission);

        // Tres semanas después del límite del segundo envío: se permite y queda como vencido.
        now = new(2027, 5, 30, 15, 0, 0, TimeSpan.Zero);
        Assert.Equal(
            new KeyDateItem("2027-05-08", "OVERDUE", true),
            (await BookletAsync(booklet.Id)).KeyDates!.SecondSubmission
        );
        Assert.True((await SubmittedAsync(booklet.Id, number: 2)).IsLate);
        var afterSecond = await BookletAsync(booklet.Id);
        Assert.Equal(
            new KeyDateItem("2027-05-08", "MET", true),
            afterSecond.KeyDates!.SecondSubmission
        );
        Assert.Equal("2027-01-30", afterSecond.KeyDates.StartDate);

        await SetSubmissionStatusAsync("OBSERVED");
        Assert.Equal(new(2, 2, true), (await BookletAsync(booklet.Id)).NextSubmission);
        await SetSubmissionStatusAsync("APPROVED");
        Assert.Equal(new(3, 1, false), (await BookletAsync(booklet.Id)).NextSubmission);

        Authenticate(beto);
        using var third = await SubmitAsync(booklet.Id, "CUBS", 3);
        await AssertProblemAsync(
            third,
            HttpStatusCode.Conflict,
            "urn:dsc:submission:third-not-available"
        );

        // Con el tercero solo habilitado no se inicia IM III; con el tercero hecho, sí (68 E5).
        Authenticate(ana);
        Assert.Equal(
            "THIRD_SUBMISSION_REQUIRED",
            (await GetAsync<MyBookletsItem>(MyBooklets)).Start.BlockedReason
        );
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO submission (booklet_id, number, version, status, submitted_at, submitted_by_person_id)
                VALUES ({booklet.Id}, 3, 1, 'UNDER_REVIEW', now(), {beto})
            """
        );
        Assert.True((await GetAsync<MyBookletsItem>(MyBooklets)).Start.CanStart);
    }

    [Fact]
    public async Task List_ReturnsEveryVersionToWhoeverReadsTheBooklet()
    {
        var booklet = await AdvisedBookletAsync();
        var path = $"{Booklets}/{booklet.Id}/submissions";
        Assert.Empty(await GetAsync<SubmissionItem[]>(path));
        await SubmittedAsync(booklet.Id);
        await SetSubmissionStatusAsync("APPROVED");
        await SubmittedAsync(booklet.Id, number: 2);

        foreach (var (person, role) in new[] { (ana, "SCOUT_LEADER"), (Eva, TrainingManager) })
        {
            Authenticate(person, role);
            var all = await GetAsync<SubmissionItem[]>(path);
            Assert.Equal([(1, 1), (2, 1)], all.Select(s => (s.Number, s.Version)));
            Assert.All(all, s => Assert.Equal(2, s.Files.Length));
        }
        Authenticate(Carla);
        using var forbidden = await client.GetAsync(path);
        await AssertProblemAsync(
            forbidden,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
        using var unknown = await client.GetAsync($"{Booklets}/999/submissions");
        await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "urn:dsc:booklet:not-found");
    }

    private Task<HttpResponseMessage> RejectBranchAsync(
        long bookletId,
        string? branchCode = "CUBS"
    ) => client.PostAsJsonAsync($"{Booklets}/{bookletId}/incorrect-branch", new { branchCode });
}
