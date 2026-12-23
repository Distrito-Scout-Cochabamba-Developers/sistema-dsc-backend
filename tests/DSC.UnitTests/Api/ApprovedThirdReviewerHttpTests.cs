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

    private async Task AssertReviewerKeptAsync(long bookletId)
    {
        Assert.Equal(Hugo, await ReviewerOfAsync(bookletId));
        Assert.Equal("ACCEPTED", Assert.Single(await AssignmentsAsync(Hugo)).Status);
        Assert.Empty(await AssignmentsAsync(Iris));
        Assert.Empty(await NotificationsAsync(Iris, "REVIEW_ASSIGNED"));
        Assert.Empty(await NotificationsAsync(Manager, "NO_REVIEWER_AVAILABLE"));
    }
}
