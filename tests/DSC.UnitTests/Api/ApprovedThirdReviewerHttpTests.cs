using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Api;

/// <summary>Con el tercer envío aprobado no se busca otro revisor: ya no queda nada por revisar.</summary>
[Collection("Training requirements PostgreSQL 4")]
public class ApprovedThirdReviewerHttpTests(RequirementsPostgres postgres)
    : ThirdSubmissionHttpHost(postgres)
{
    private const long Manager = 961;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await RoleHolderAsync(Manager, TrainingManager);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemovingTheReviewerNeitherReassignsNorWarns(bool withCandidate)
    {
        var booklet = await ApprovedThirdAsync();
        if (withCandidate)
            await MemberAsync(Iris);
        Authenticate(Eva, TrainingManager);
        var member = Assert.Single(
            await GetAsync<MembershipItem[]>(Members),
            m => m.Person.PersonId == Hugo
        );

        using var response = await RemoveAsync(member.Id);

        var removed = await ReadAsync<MembershipItem>(response, HttpStatusCode.OK);
        Assert.Equal("REMOVED", removed.Status);
        await AssertReviewerKeptAsync(booklet.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheReviewerWhoBecomesTheAdvisorIsNotReplaced(bool withCandidate)
    {
        var booklet = await ApprovedThirdAsync();
        if (withCandidate)
            await MemberAsync(Iris);
        await GrantAsync(Hugo, "IM III");
        await GrantAsync(Hugo, "ASESOR_PERSONAL_FORMACION");
        await ActAsync(ana, booklet.Advisory!.Id, "terminate");
        var request = await RequestAsync(booklet.Id, Hugo);

        var accepted = await ActAsync(Hugo, request.Id, "accept");

        Assert.Equal("ACCEPTED", accepted.Status);
        await AssertReviewerKeptAsync(booklet.Id);
    }

    [Fact]
    public async Task ApprovingTheThirdSubmissionBeforeTheRemovalOfItsReviewerKeepsTheReviewer()
    {
        var (bookletId, approve, remove) = await ApprovalAndRemovalAsync();

        var responses = await CompeteForBookletAsync(bookletId, approve, remove);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        await AssertReviewerKeptAsync(bookletId);
    }

    [Fact]
    public async Task RemovingTheReviewerBeforeTheThirdSubmissionIsApprovedReplacesTheReviewer()
    {
        var (bookletId, approve, remove) = await ApprovalAndRemovalAsync();
        await MemberAsync(Iris);

        var responses = await CompeteForBookletAsync(bookletId, remove, approve);

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Forbidden],
            responses.Select(r => r.StatusCode)
        );
        Assert.Equal(Iris, await ReviewerOfAsync(bookletId));
        Assert.Equal("IN_PROGRESS", (await BookletAsync(bookletId)).Status);
        Assert.Equal("REPLACED", Assert.Single(await AssignmentsAsync(Hugo)).Status);
        using var lost = await client.GetAsync($"{Booklets}/{bookletId}/submissions");
        Assert.Equal(HttpStatusCode.Forbidden, lost.StatusCode);
    }

    private async Task<(
        long BookletId,
        Func<Task<HttpResponseMessage>> Approve,
        Func<Task<HttpResponseMessage>> Remove
    )> ApprovalAndRemovalAsync()
    {
        var booklet = await ReadyForThirdAsync();
        var third = await ThirdAsync(booklet.Id, 1);
        Authenticate(Eva, TrainingManager);
        var member = (await GetAsync<MembershipItem[]>(Members)).Single(m =>
            m.Person.PersonId == Hugo
        );
        return (
            booklet.Id,
            () =>
            {
                Authenticate(Hugo);
                return ReviewAsync(third.Id, "APPROVED");
            },
            () => RemoveAsync(member.Id)
        );
    }

    private async Task AssertReviewerKeptAsync(long bookletId)
    {
        Assert.Equal(Hugo, await ReviewerOfAsync(bookletId));
        Assert.Equal("ACCEPTED", Assert.Single(await AssignmentsAsync(Hugo)).Status);
        Assert.Empty(await AssignmentsAsync(Iris));
        Assert.Empty(await NotificationsAsync(Iris, "REVIEW_ASSIGNED"));
        Assert.Empty(await NotificationsAsync(Manager, "NO_REVIEWER_AVAILABLE"));
    }
}
