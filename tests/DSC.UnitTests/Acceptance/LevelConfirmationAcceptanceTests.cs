using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

/// <summary>Historia 6.2 (#152).</summary>
[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 6")]
public class LevelConfirmationAcceptanceTests(RequirementsPostgres postgres)
    : ApprovalAcceptanceHost(postgres)
{
    private const string Granted = "LEVEL_GRANTED";

    [Fact(DisplayName = "Escenario 1: Confirmación por lotes")]
    public async Task Scenario1_ThreeOfFiveAreConfirmedAndTwoStayPending()
    {
        await EnrollAsync(Hugo);
        var booklets = new BookletItem[5];
        for (var i = 0; i < booklets.Length; i++)
            booklets[i] = await OtherApprovedThirdAsync();
        Assert.Equal(booklets.Select(b => b.Id), await PendingIdsAsync());
        var (confirmed, notYet) = (booklets[..3], booklets[3..]);

        await DecideAsync([
            .. confirmed.Select(b => (b.Id, "CONFIRM")),
            .. notYet.Select(b => (b.Id, "NOT_YET")),
        ]);

        foreach (var booklet in confirmed)
        {
            var level = Assert.Single(await LevelsAsync(booklet.Leader.PersonId));
            Assert.Equal(
                ("IM I-II", "2027-03-06", "LEVEL_CONFIRMATION", Eva),
                (level.LevelCode, level.GrantedOn, level.Origin, level.GrantedBy.PersonId)
            );
        }
        foreach (var booklet in notYet)
            Assert.Empty(await LevelsAsync(booklet.Leader.PersonId));
        Assert.Equal(notYet.Select(b => b.Id), await PendingIdsAsync());
    }

    [Fact(DisplayName = "Escenario 2: Módulos voluntarios usados")]
    public async Task Scenario2_BothPresentedVoluntaryModulesAreNotPresentableForTheNextLevel()
    {
        var bookletId = await ApprovedThirdAsync(legal, tierra, equipos);
        await DecideAsync((bookletId, "CONFIRM"));

        var next = await StartNextAsync();

        Assert.Equal("IM III", next.LevelCode);
        Assert.Equal([legal], IdsOf(await PresentableAsync(next.Id)));
    }

    [Fact(DisplayName = "Escenario 3: Notificación")]
    public async Task Scenario3_TheLeaderAndTheAdvisorAreNotified()
    {
        var bookletId = await ApprovedThirdAsync();
        Assert.Empty(await NotificationsAsync(ana, Granted));
        Assert.Empty(await NotificationsAsync(beto, Granted));

        await DecideAsync((bookletId, "CONFIRM"));

        Assert.Equal(
            "/formacion/cuadernillo",
            Assert.Single(await NotificationsAsync(ana, Granted)).Link
        );
        Assert.Equal(
            "/formacion/asesorias",
            Assert.Single(await NotificationsAsync(beto, Granted)).Link
        );
    }

    [Fact(DisplayName = "Escenario 4: Rol no autorizado")]
    public async Task Scenario4_OnlyTheTrainingManagerConfirms()
    {
        var bookletId = await ApprovedThirdAsync();
        foreach (
            var (personId, role) in new[]
            {
                (Carla, AdultsCoordinator),
                (Carla, Secretary),
                (beto, "SCOUT_LEADER"),
                (Hugo, "SCOUT_LEADER"),
            }
        )
        {
            Authenticate(personId, role);
            using var response = await PostDecisionsAsync((bookletId, "CONFIRM"));
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal([bookletId], await PendingIdsAsync());
        Assert.Empty(await LevelsAsync(ana));
    }

    private async Task<long[]> PendingIdsAsync() =>
        [.. (await PendingAsync()).Select(p => p.BookletId).Order()];
}
