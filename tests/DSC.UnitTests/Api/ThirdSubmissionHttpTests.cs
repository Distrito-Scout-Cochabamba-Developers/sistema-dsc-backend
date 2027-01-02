using System.Net;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

/// <summary>Historia 6.1 (#150): tercer envío con los módulos elegidos y su cotejo (#301).</summary>
[Collection("Training requirements PostgreSQL 3")]
public class ThirdSubmissionHttpTests(RequirementsPostgres postgres)
    : ThirdSubmissionHttpHost(postgres)
{
    private sealed record DetailItem(SubmissionItem[] Submissions);

    [Fact]
    public async Task Scenario1_TheReviewerSeesTheMetCheckAndTheUsualNoticesAndFiles()
    {
        await ApproveAsync(Recent, Legal, Auxilios, Tierra);
        var booklet = await ReadyForThirdAsync();
        Assert.Equal(new(3, 1, true), booklet.NextSubmission);

        var third = await ThirdAsync(booklet.Id, 1, Legal, Auxilios, Tierra);

        Assert.Equal((3, 1, "UNDER_REVIEW"), (third.Number, third.Version, third.Status));
        Assert.Equal(
            $"/formacion/revisiones/{third.Id}",
            (await NotificationsAsync(Hugo, "SUBMISSION_MADE")).Last().Link
        );
        Assert.Equal(3, (await NotificationsAsync(ana, "SUBMISSION_MADE")).Length);
        Authenticate(Hugo);
        var all = await GetAsync<SubmissionItem[]>($"{Booklets}/{booklet.Id}/submissions");
        Assert.All(all.Where(s => s.Number < 3), s => Assert.Null(s.ModuleCheck));
        var check = all.Single(s => s.Number == 3).ModuleCheck!;
        Assert.True(check.MeetsRequirement);
        Assert.Equal([Legal, Auxilios, Tierra], IdsOf(check));
        Assert.Equal(("2027-03-06", "IM I-II"), (check.AsOf, check.LevelCode));
        using var file = await client.GetAsync($"/api/v1/files/{third.Files[0].FileId}");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Authenticate(Eva, TrainingManager);
        var detail = await GetAsync<DetailItem>($"{Booklets}/{booklet.Id}/detail");
        Assert.Equal(
            IdsOf(check),
            IdsOf(detail.Submissions.Single(s => s.Number == 3).ModuleCheck)
        );
    }

    [Fact]
    public async Task Scenario2_APartialSelectionThatDoesNotMeetTheRequirementIsAccepted()
    {
        await ApproveAsync(Recent, Legal, Auxilios, Tierra);
        var booklet = await ReadyForThirdAsync();

        var check = (await ThirdAsync(booklet.Id, 1, Legal, Tierra)).ModuleCheck!;

        Assert.Equal([Legal, Tierra], IdsOf(check));
        Assert.Equal(
            (1, 2, false),
            (check.MandatoryCount, check.TotalCount, check.MeetsRequirement)
        );
    }

    [Fact]
    public async Task WithoutModulesTheThirdSubmissionIsStillAccepted()
    {
        var booklet = await ReadyForThirdAsync();

        var check = (await ThirdAsync(booklet.Id, 1)).ModuleCheck!;

        Assert.Empty(check.Modules);
        Assert.False(check.MeetsRequirement);
    }

    [Fact]
    public async Task AnObservedThirdIsResentWithAnotherSelectionAndEveryVersionKeepsItsCheck()
    {
        await ApproveAsync(Recent, Legal, Auxilios, Tierra);
        var booklet = await ReadyForThirdAsync();
        var first = await ThirdAsync(booklet.Id, 1, Legal);
        var reviewed = await ReviewedAsync(first);
        Assert.Equal([Legal], IdsOf(reviewed.ModuleCheck));
        Assert.Equal(new(3, 2, true), (await BookletAsync(booklet.Id)).NextSubmission);
        var second = await ThirdAsync(booklet.Id, 2, Legal, Auxilios, Tierra);
        await ReviewedAsync(second, "APPROVED");

        // Nada de lo que cambie después altera lo ya enviado.
        await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE training_level_requirement SET total_modules_count = 9;
            UPDATE training_module SET name = name || ' (nuevo)';
            UPDATE prior_module_record SET approval_date = DATE '2020-01-01';
            DELETE FROM training_level_mandatory_module;
            """
        );
        Authenticate(beto);
        var thirds = (await GetAsync<SubmissionItem[]>($"{Booklets}/{booklet.Id}/submissions"))
            .Where(s => s.Number == 3)
            .Select(s => s.ModuleCheck!)
            .ToArray();
        Assert.Equal([false, true], thirds.Select(c => c.MeetsRequirement));
        Assert.All(thirds, c => Assert.Equal(new RequirementItem(2, 3), c.Requirement));
        Assert.Equal(new(Legal, "Legal", "MANDATORY", Recent), Assert.Single(thirds[0].Modules));
        Assert.Equal([Legal, Auxilios, Tierra], IdsOf(thirds[1]));
        Assert.Equal("THIRD_SUBMISSION_APPROVED", (await BookletAsync(booklet.Id)).Status);
    }

    [Fact]
    public async Task RepeatedUnknownOrNotPresentableModulesAreRejectedWithoutStoringAnything()
    {
        await ApproveAsync(Recent, Legal);
        await ApproveAsync("2025-03-05", Tierra);
        var booklet = await ReadyForThirdAsync();

        await AssertNotPresentableAsync(booklet.Id, Legal, Legal);
        await AssertNotPresentableAsync(booklet.Id, Legal, 99999);
        await AssertNotPresentableAsync(booklet.Id, Tierra);
    }

    [Fact]
    public async Task ModulesAreRejectedInTheFirstAndSecondSubmissions()
    {
        await ApproveAsync(Recent, Legal);
        await MemberAsync(Hugo);
        var booklet = await AdvisedBookletAsync();
        Authenticate(beto);
        using (var first = await SubmitAsync(booklet.Id, "CUBS", 1, 1, [Legal]))
            await AssertProblemAsync(first, HttpStatusCode.BadRequest, null);
        Assert.Equal(0, StoredFiles);
        var made = await SubmittedAsync(booklet.Id);
        await AnswerAsync(Hugo, "accept");
        await ReviewedAsync(made);
        Authenticate(beto);

        using var second = await SubmitAsync(booklet.Id, null, 2, 1, [Legal]);

        await AssertProblemAsync(second, HttpStatusCode.BadRequest, null);
        Assert.Single((await BookletAsync(booklet.Id)).Submissions);
    }

    [Fact]
    public async Task AModuleUsedWhileTheSubmissionWaitsIsRejected()
    {
        await ApproveAsync(Recent, Tierra);
        var booklet = await ReadyForThirdAsync();
        var files = StoredFiles;

        var response = Assert.Single(
            await CompeteForLeaderAsync(
                () => UseInLevelAsync(Tierra, "IM III"),
                () => SubmitThirdAsync(booklet.Id, 1, Tierra)
            )
        );

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, NotPresentable);
        Assert.Equal(files, StoredFiles);
    }

    [Fact]
    public async Task OfTwoSimultaneousThirdSubmissionsOnlyOneTakesTheVoluntaryModule()
    {
        await ApproveAsync(Recent, Tierra);
        var first = await ReadyForThirdAsync();
        await ReviewedAsync(await ThirdAsync(first.Id, 1));
        var second = await AnotherReadyForThirdAsync();

        var responses = await CompeteForLeaderAsync(
            () => Task.CompletedTask,
            () => SubmitThirdAsync(first.Id, 2, Tierra),
            () => SubmitThirdAsync(second.Id, 1, Tierra)
        );

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        var rejected = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.Created);
        await AssertProblemAsync(rejected, HttpStatusCode.BadRequest, NotPresentable);
        Assert.Equal(1, await ScalarAsync("SELECT count(*) AS \"Value\" FROM presented_module"));
    }

    /// <summary>
    /// Retiene al dirigente hasta que todas las peticiones esperan, ejecuta <paramref name="meanwhile"/> y lo suelta.
    /// </summary>
    private async Task<HttpResponseMessage[]> CompeteForLeaderAsync(
        Func<Task> meanwhile,
        params Func<Task<HttpResponseMessage>>[] requests
    )
    {
        await using var other = OpenDb();
        await using var transaction = await other.Database.BeginTransactionAsync();
        await other.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM scout_leader WHERE person_id = {ana} FOR NO KEY UPDATE"
        );
        var pending = new List<Task<HttpResponseMessage>>();
        foreach (var send in requests)
        {
            pending.Add(send());
            await db.WaitForBlockedAsync(pending.Count);
        }
        await meanwhile();
        await transaction.RollbackAsync();
        return await Task.WhenAll(pending);
    }
}
