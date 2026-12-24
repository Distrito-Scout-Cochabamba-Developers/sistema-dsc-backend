using System.Net;
using DSC.Api.BackgroundJobs;
using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using DSC.UnitTests.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public sealed class ExpireReviewCommissionInvitationsRuleTests(RequirementsPostgres postgres)
    : ReviewCommissionHttpHost(postgres)
{
    [Fact]
    public async Task ExpiresOverduePendingInvitationsAndLeavesOthersUntouched()
    {
        AuthenticateManager();
        var anaInvite = await InviteOkAsync(AnaEligible);
        var luisInvite = await InviteOkAsync(LuisEligible);

        Clock.Now = InitialNow.AddHours(1);
        Authenticate(LuisUser, LuisEligible, "SCOUT_LEADER");
        using (
            var accept = await client.PostAsync($"{InvitationsPath}/{luisInvite.Id}/accept", null)
        )
            Assert.Equal(HttpStatusCode.OK, accept.StatusCode);

        Clock.Now = InitialNow.AddDays(1);
        AuthenticateManager();
        var joseInvite = await InviteOkAsync(JoseEligiblePena);

        var runner = app.Services.GetRequiredService<DailyAlertRunner>();

        Clock.Now = InitialNow.AddDays(7).AddSeconds(-1);
        await runner.RunAsync(CancellationToken.None);
        Assert.Equal(
            ReviewCommissionMembershipStatus.Pending,
            (await LoadAsync(anaInvite.Id)).Status
        );
        Assert.Equal(
            ReviewCommissionMembershipStatus.Pending,
            (await LoadAsync(joseInvite.Id)).Status
        );

        Clock.Now = InitialNow.AddDays(7);
        await runner.RunAsync(CancellationToken.None);

        var anaAfter = await LoadAsync(anaInvite.Id);
        Assert.Equal(ReviewCommissionMembershipStatus.Expired, anaAfter.Status);
        Assert.Equal(2, anaAfter.Changes.Count);
        var expiredChange = anaAfter.Changes.Last();
        Assert.Equal(ReviewCommissionMembershipStatus.Expired, expiredChange.Status);
        Assert.Null(expiredChange.ChangedByUserId);
        Assert.Equal(InitialNow.AddDays(7).UtcDateTime, expiredChange.ChangedAt);

        Assert.Equal(
            ReviewCommissionMembershipStatus.Pending,
            (await LoadAsync(joseInvite.Id)).Status
        );
        Assert.Equal(
            ReviewCommissionMembershipStatus.Accepted,
            (await LoadAsync(luisInvite.Id)).Status
        );

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var members = await scope
                .ServiceProvider.GetRequiredService<IReviewCommissionRepository>()
                .ListMemberPersonIdsAsync(CancellationToken.None);
            Assert.Equal([LuisEligible], members);
        }

        Clock.Now = InitialNow.AddDays(8);
        await runner.RunAsync(CancellationToken.None);
        Assert.Equal(
            ReviewCommissionMembershipStatus.Expired,
            (await LoadAsync(joseInvite.Id)).Status
        );
    }

    [Fact]
    public async Task RunningDailyRuleRepeatedlyIsIdempotentAndAllowsReinviting()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);
        var runner = app.Services.GetRequiredService<DailyAlertRunner>();

        Clock.Now = InitialNow.AddDays(7);
        await runner.RunAsync(CancellationToken.None);
        await runner.RunAsync(CancellationToken.None);
        Clock.Now = InitialNow.AddDays(8);
        await runner.RunAsync(CancellationToken.None);

        var expired = await LoadAsync(invited.Id);
        Assert.Equal(ReviewCommissionMembershipStatus.Expired, expired.Status);
        Assert.Equal(2, expired.Changes.Count);
        Assert.Equal(InitialNow.AddDays(7).UtcDateTime, expired.Changes.Last().ChangedAt);

        var reinvited = await InviteOkAsync(AnaEligible);
        Assert.NotEqual(invited.Id, reinvited.Id);
        Assert.Equal(ReviewCommissionMembershipStatus.Pending, reinvited.Status);
    }

    [Fact]
    public async Task IsSafeWhenSimultaneousAcceptanceCommitsFirst()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);
        var runner = app.Services.GetRequiredService<DailyAlertRunner>();

        await using var acceptDb = OpenSeparateDb();
        await using var acceptTx = await acceptDb.Database.BeginTransactionAsync();
        var acceptRepo = new ReviewCommissionRepository(acceptDb);
        var locked = (await acceptRepo.FindForUpdateAsync(invited.Id, CancellationToken.None))!;

        Clock.Now = InitialNow.AddDays(7);
        var expireTask = runner.RunAsync(CancellationToken.None);
        await Task.Delay(150);
        Assert.False(expireTask.IsCompleted);

        locked.TryAccept(
            AnaEligible,
            AnaUser,
            EligibleLevels.Of(AnaEligible),
            InitialNow.AddDays(7).AddSeconds(-1).UtcDateTime
        );
        await acceptRepo.SaveAsync(CancellationToken.None);
        await acceptTx.CommitAsync();

        await expireTask;

        var saved = await LoadAsync(invited.Id);
        Assert.Equal(ReviewCommissionMembershipStatus.Accepted, saved.Status);
        Assert.Equal(2, saved.Changes.Count);
        Assert.Equal(ReviewCommissionMembershipStatus.Accepted, saved.Changes.Last().Status);
    }

    [Fact]
    public async Task IsSafeWhenSimultaneousExpirationCommitsFirst()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);

        await using var expireDb = OpenSeparateDb();
        await using var expireTx = await expireDb.Database.BeginTransactionAsync();
        var expireRepo = new ReviewCommissionRepository(expireDb);
        var overdue = await expireRepo.ListOverdueForUpdateAsync(
            InitialNow.AddDays(7).UtcDateTime,
            CancellationToken.None
        );
        Assert.Single(overdue).TryExpire(InitialNow.AddDays(7).UtcDateTime);
        await expireRepo.SaveAsync(CancellationToken.None);

        Clock.Now = InitialNow.AddDays(7).AddSeconds(-1);
        using var anaClient = CreateClient(AnaUser, AnaEligible, "SCOUT_LEADER");
        var acceptTask = anaClient.PostAsync($"{InvitationsPath}/{invited.Id}/accept", null);
        await Task.Delay(150);
        Assert.False(acceptTask.IsCompleted);

        await expireTx.CommitAsync();

        using var acceptResponse = await acceptTask;
        await AssertProblemAsync(
            acceptResponse,
            HttpStatusCode.Conflict,
            "urn:dsc:review-commission:invitation-expired"
        );

        var saved = await LoadAsync(invited.Id);
        Assert.Equal(ReviewCommissionMembershipStatus.Expired, saved.Status);
        Assert.Equal(2, saved.Changes.Count);
    }

    private async Task<ReviewCommissionMembership> LoadAsync(long id)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return (
            await scope
                .ServiceProvider.GetRequiredService<IReviewCommissionRepository>()
                .FindByIdAsync(id, CancellationToken.None)
        )!;
    }
}

[Collection("Training requirements PostgreSQL")]
public sealed class ExpireReviewCommissionCustomValidityRuleTests(RequirementsPostgres postgres)
    : ReviewCommissionHttpHost(postgres)
{
    protected override Dictionary<string, string?> ExtraConfiguration =>
        new() { ["ReviewCommission:InvitationValidityDays"] = "3" };

    [Fact]
    public async Task ExpiresAtConfiguredValidityInsteadOfSevenDays()
    {
        AuthenticateManager();
        var invited = await InviteOkAsync(AnaEligible);
        var runner = app.Services.GetRequiredService<DailyAlertRunner>();

        Clock.Now = InitialNow.AddDays(2);
        await runner.RunAsync(CancellationToken.None);
        Assert.Equal(ReviewCommissionMembershipStatus.Pending, (await LoadStatusAsync(invited.Id)));

        Clock.Now = InitialNow.AddDays(3);
        await runner.RunAsync(CancellationToken.None);
        Assert.Equal(ReviewCommissionMembershipStatus.Expired, (await LoadStatusAsync(invited.Id)));
    }

    private async Task<string> LoadStatusAsync(long id)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return (
            await scope
                .ServiceProvider.GetRequiredService<IReviewCommissionRepository>()
                .FindByIdAsync(id, CancellationToken.None)
        )!.Status;
    }
}
