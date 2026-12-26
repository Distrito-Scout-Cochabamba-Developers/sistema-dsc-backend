using System.Net;
using System.Net.Http.Json;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class MyCapabilitiesHttpTests(RequirementsPostgres postgres)
    : ReviewAssignmentHttpHost(postgres)
{
    private const string Capabilities = "/api/v1/me/capabilities";
    private static readonly CapabilitiesItem None = new(false, false, false);

    private sealed record CapabilitiesItem(bool CanAdvise, bool CanReview, bool CanTakeAttendance);

    private Task<CapabilitiesItem> CapabilitiesAsync(long? personId, string role = "SCOUT_LEADER")
    {
        Authenticate(personId, role);
        return GetAsync<CapabilitiesItem>(Capabilities);
    }

    [Fact]
    public async Task RequiresASession()
    {
        client.DefaultRequestHeaders.Authorization = null;
        using var response = await client.GetAsync(Capabilities);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("IM III")]
    [InlineData("ASESOR_PERSONAL_FORMACION")]
    public async Task OnlyBothCurrentLevelsMakeAnAdvisor(string withdrawnLevel)
    {
        Assert.Equal(None with { CanAdvise = true }, await CapabilitiesAsync(Carla));
        Assert.Equal(None, await CapabilitiesAsync(Dora));
        Assert.Equal(None, await CapabilitiesAsync(ana));

        await db.WithdrawLevelAsync(Carla, withdrawnLevel, GrantingUser);

        Assert.Equal(None, await CapabilitiesAsync(Carla));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("accept")]
    [InlineData("reject")]
    public async Task AnAdvisorWithoutLevelsKeepsTheirAdvisories(string? answer)
    {
        var booklet = await StartAsync(Carla);
        if (answer is not null)
            await ActAsync(Carla, booklet.Advisory!.Id, answer);
        await db.WithdrawLevelAsync(Carla, "IM III", GrantingUser);

        Assert.True((await CapabilitiesAsync(Carla)).CanAdvise);
        Assert.False((await CapabilitiesAsync(ana)).CanAdvise);
    }

    [Theory]
    [InlineData("ACCEPTED", true)]
    [InlineData("PENDING", false)]
    [InlineData("REJECTED", false)]
    [InlineData("EXPIRED", false)]
    public async Task OnlyCurrentMembersReview(string status, bool canReview)
    {
        await JoinCommissionAsync(Hugo, status);

        Assert.Equal(None with { CanReview = canReview }, await CapabilitiesAsync(Hugo));
        Assert.Equal(None, await CapabilitiesAsync(Iris));
    }

    [Fact]
    public async Task ARemovedMemberOnlyKeepsReviewsTheyWereAssigned()
    {
        var hugo = await JoinCommissionAsync(Hugo);
        var iris = await JoinCommissionAsync(Iris);
        await LoadAsync(Iris, 1, "LEVEL_CONFIRMED");
        foreach (var membership in new[] { hugo, iris })
        {
            using var response = await RemoveAsync(membership);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.False((await CapabilitiesAsync(Hugo)).CanReview);
        Assert.True((await CapabilitiesAsync(Iris)).CanReview);
    }

    [Theory]
    [InlineData("DISTRICT_SECRETARY", true)]
    [InlineData(AdultsCoordinator, true)]
    [InlineData(TrainingManager, false)]
    [InlineData("SCOUT_LEADER", false)]
    public async Task WithoutALeaderRecordOrSessionsOnlyTheRoleCounts(string role, bool attendance)
    {
        var expected = None with { CanTakeAttendance = attendance };

        Assert.Equal(expected, await CapabilitiesAsync(Eva, role));
        Assert.Equal(expected, await CapabilitiesAsync(null, role));
    }
}

[Collection("Training requirements PostgreSQL")]
public class MyAttendanceCapabilityHttpTests(RequirementsPostgres postgres)
    : AttendanceListHttpHost(postgres)
{
    private sealed record CapabilitiesItem(bool CanTakeAttendance);

    private async Task<bool> CanTakeAttendanceAsync(Actor actor)
    {
        Authenticate(actor);
        return (
            await client.GetFromJsonAsync<CapabilitiesItem>("/api/v1/me/capabilities")
        )!.CanTakeAttendance;
    }

    [Fact]
    public async Task SpeakersTakeAttendanceWithoutARole()
    {
        Assert.True(await CanTakeAttendanceAsync(Diego));
        Assert.True(await CanTakeAttendanceAsync(Olga));
        Assert.True(await CanTakeAttendanceAsync(Sara));
        Assert.False(await CanTakeAttendanceAsync(Ana));
    }

    [Fact]
    public async Task ASpeakerOfOnlyACancelledSessionStillHasItListed()
    {
        await db.Database.ExecuteSqlAsync(
            $"""
            DELETE FROM training_module_instructor
            WHERE person_id = {Diego.PersonId} AND training_module_schedule_id <> {CancelledSchedule}
            """
        );

        Assert.True(await CanTakeAttendanceAsync(Diego));
        Assert.Single(
            (await client.GetFromJsonAsync<SessionItem[]>($"{SessionsPath}?scope=mine"))!
        );
    }
}
