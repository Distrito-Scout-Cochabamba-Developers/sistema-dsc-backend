using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 3")]
public class ReviewerAssignmentAcceptanceTests(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    [Fact(DisplayName = "Escenario 1: Prioridad de grupo y rama")]
    public async Task Scenario1_OtherGroupAndPastBranchOutweighThreeReviews()
    {
        await EnrollAsync(Hugo, "ROVERS");
        await CreateAsync(Write("CUBS", "2017-01-01", "2019-12-31"));
        for (var i = 0; i < 3; i++)
            await SubmitForLeaderAsync(2100 + i, "ROVERS");
        Assert.Equal(3, (await AssignmentsAsync(Hugo)).Length);
        await EnrollAsync(Iris, "SCOUTS");
        await EnrollAsync(Juan, sameGroup: true);

        var booklet = await SubmittedBookletAsync();

        Assert.Equal(Hugo, booklet.Reviewer?.PersonId);
        Assert.Empty(await AssignmentsAsync(Iris));
        Assert.Empty(await AssignmentsAsync(Juan));
    }

    [Fact(DisplayName = "Escenario 2: Rechazo de la asignación")]
    public async Task Scenario2_RejectedBookletNeverReturnsToFirstReviewer()
    {
        await EnrollAsync(Hugo);
        await EnrollAsync(Iris, "SCOUTS");
        var booklet = await AdvisedBookletAsync();
        var submission = await SubmittedAsync(booklet.Id);
        await AssertAssignedAsync(Hugo, submission);

        Assert.Equal("REJECTED", (await AnswerAsync(Hugo, "reject")).Status);

        await AssertAssignedAsync(Iris, submission);
        await AnswerAsync(Iris, "reject");
        Assert.Null(await ReviewerOfAsync(booklet.Id));
        Assert.Equal("REJECTED", Assert.Single(await AssignmentsAsync(Hugo)).Status);
    }

    [Fact(DisplayName = "Escenario 3: Desempate por carga")]
    public async Task Scenario3_OneReviewBeatsFourForTheSameBranch()
    {
        await EnrollAsync(Hugo);
        for (var i = 0; i < 4; i++)
            await SubmitForLeaderAsync(2100 + i, "CUBS");
        await EnrollAsync(Iris);
        await SubmitForLeaderAsync(2104, "CUBS");
        Assert.Equal(4, (await AssignmentsAsync(Hugo)).Length);
        Assert.Single(await AssignmentsAsync(Iris));

        Assert.Equal(Iris, (await SubmittedBookletAsync()).Reviewer?.PersonId);
    }

    [Fact(DisplayName = "Escenario 4: Excluir al asesor")]
    public async Task Scenario4_AdvisorCannotReviewEvenWithHigherPriority()
    {
        await EnrollAsync(beto);
        await EnrollAsync(Iris, "SCOUTS", sameGroup: true);

        Assert.Equal(Iris, (await SubmittedBookletAsync()).Reviewer?.PersonId);
        Assert.Empty(await AssignmentsAsync(beto));
    }

    [Fact(DisplayName = "Escenario 5: Sin candidatos")]
    public async Task Scenario5_UnassignedBookletAlertsManager()
    {
        await AppointManagerAsync();

        var booklet = await SubmittedBookletAsync();

        Assert.Null(booklet.Reviewer);
        Assert.Equal("UNDER_REVIEW", Assert.Single(booklet.Submissions).Status);
        var alert = Assert.Single(await NotificationsAsync(Eva, "NO_REVIEWER_AVAILABLE"));
        Assert.Equal($"/formacion/cuadernillo/{booklet.Id}/envios", alert.Link);
    }

    [Fact(DisplayName = "Escenario 6: Mismo revisor")]
    public async Task Scenario6_SecondSubmissionKeepsTheReviewerDespiteABetterCandidate()
    {
        await EnrollAsync(Hugo, "SCOUTS", sameGroup: true);
        var booklet = await AdvisedBookletAsync();
        var first = await SubmittedAsync(booklet.Id);
        await AnswerAsync(Hugo, "accept");
        await ReviewedAsync(first);
        // Iris gana en grupo, rama y carga: sería la elegida si se volviera a asignar.
        await EnrollAsync(Iris);

        var second = await SubmittedAsync(booklet.Id, number: 2);

        Assert.Equal(Hugo, await ReviewerOfAsync(booklet.Id));
        Assert.Empty(await AssignmentsAsync(Iris));
        Assert.Equal(Hugo, (await ReviewedAsync(second)).Review!.Reviewer.PersonId);
    }
}
