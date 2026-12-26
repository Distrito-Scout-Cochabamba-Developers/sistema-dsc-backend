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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovingTheThirdSubmissionRacesTheRemovalOfItsReviewer(bool approvalFirst)
    {
        var booklet = await ReadyForThirdAsync();
        var third = await ThirdAsync(booklet.Id, 1);
        if (!approvalFirst)
            await MemberAsync(Iris);
        Authenticate(Eva, TrainingManager);
        var member = (await GetAsync<MembershipItem[]>(Members)).Single(m =>
            m.Person.PersonId == Hugo
        );
        Func<Task<HttpResponseMessage>> approve = () =>
        {
            Authenticate(Hugo);
            return ReviewAsync(third.Id, "APPROVED");
        };
        Func<Task<HttpResponseMessage>> remove = () => RemoveAsync(member.Id);

        var responses = await CompeteForBookletAsync(
            booklet.Id,
            approvalFirst ? [approve, remove] : [remove, approve]
        );

        Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
        if (approvalFirst)
        {
            Assert.Equal(HttpStatusCode.OK, responses[1].StatusCode);
            await AssertReviewerKeptAsync(booklet.Id);
            return;
        }
        Assert.Equal(HttpStatusCode.Forbidden, responses[1].StatusCode);
        Assert.Equal(Iris, await ReviewerOfAsync(booklet.Id));
        Assert.Equal("IN_PROGRESS", (await BookletAsync(booklet.Id)).Status);
        Assert.Equal("REPLACED", Assert.Single(await AssignmentsAsync(Hugo)).Status);
        using var lost = await client.GetAsync($"{Booklets}/{booklet.Id}/submissions");
        Assert.Equal(HttpStatusCode.Forbidden, lost.StatusCode);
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
