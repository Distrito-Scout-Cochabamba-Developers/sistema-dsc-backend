using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 5")]
public class CommissionRemovalAcceptanceTests(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    [Fact(DisplayName = "Escenario 5: Baja con revisiones en curso")]
    public async Task Scenario5_RemovalReassignsBothBookletsByBranchAndNotifiesEachReviewer()
    {
        var membership = await EnrollAsync(Hugo);
        var cubs = await SubmitForLeaderAsync(2100, "CUBS");
        Assert.Equal(cubs.Id, (await AnswerAsync(Hugo, "accept")).PendingSubmissionId);
        var scouts = await SubmitForLeaderAsync(2101, "SCOUTS");
        Assert.Equal(scouts.Id, (await AnswerAsync(Hugo, "accept")).PendingSubmissionId);
        await EnrollAsync(Iris, "SCOUTS");
        await EnrollAsync(Juan);
        // Con más carga que Iris, Juan solo gana el cuadernillo de Lobatos si la rama pesa más.
        await AssertAssignedAsync(Juan, await SubmitForLeaderAsync(2102, "CUBS"));
        now = now.AddDays(1);

        using var response = await RemoveAsync(membership);

        var removed = await ReadAsync<MembershipItem>(response, HttpStatusCode.OK);
        Assert.Equal("REMOVED", removed.Status);
        var change = Assert.Single(removed.Changes, c => c.Status == "REMOVED");
        Assert.Equal(Eva, change.ChangedBy?.PersonId);
        Assert.Equal(now.UtcDateTime, change.ChangedAt);
        await AssertAssignedAsync(Juan, cubs);
        await AssertAssignedAsync(Iris, scouts);
    }
}
