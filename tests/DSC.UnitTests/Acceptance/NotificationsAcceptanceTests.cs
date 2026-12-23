using System.Net;
using DSC.UnitTests.Application;

namespace DSC.UnitTests.Acceptance;

[Trait("Category", "Acceptance")]
[Collection("Training requirements PostgreSQL 3")]
public class NotificationsAcceptanceTests(RequirementsPostgres postgres)
    : ReviewerAcceptanceHost(postgres)
{
    private const string Inbox = "/api/v1/me/notifications";

    private sealed record Notice(long Id, string Link, bool IsRead);

    private sealed record Counter(int UnreadCount);

    [Fact(DisplayName = "Escenario 1: Notificación de evento")]
    public async Task Scenario1_NotificationLinksToRequest()
    {
        var started = await StartAsync(beto);
        Authenticate(beto);
        Assert.Equal(1, (await GetAsync<Counter>($"{Inbox}/unread-count")).UnreadCount);
        var notice = Assert.Single(await GetAsync<Notice[]>(Inbox));
        var request = Assert.Single(await GetAsync<AdvisoryItem[]>(MyAdvisories));
        Assert.Equal(started.Advisory!.Id, request.Id);
        Assert.Equal($"/formacion/asesorias?solicitud={request.Id}", notice.Link);
    }

    [Fact(DisplayName = "Escenario 2: Marcar como leída")]
    public async Task Scenario2_OpeningLowersUnreadCount()
    {
        await StartAsync(beto);
        Authenticate(beto);
        var notice = Assert.Single(await GetAsync<Notice[]>(Inbox));
        Assert.False(notice.IsRead);
        Assert.Equal(1, (await GetAsync<Counter>($"{Inbox}/unread-count")).UnreadCount);
        using var read = await client.PostAsync($"{Inbox}/{notice.Id}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        Assert.True(Assert.Single(await GetAsync<Notice[]>(Inbox)).IsRead);
        Assert.Equal(0, (await GetAsync<Counter>($"{Inbox}/unread-count")).UnreadCount);
    }

    [Fact(DisplayName = "Escenario 3: Alerta sin repetición")]
    public async Task Scenario3_TwoDailyRunsAlertAnOverdueReviewOnce()
    {
        await AppointManagerAsync();
        await FirstUnderReviewAsync();

        foreach (var day in new DateOnly[] { new(2027, 3, 21), new(2027, 3, 22) })
        {
            await RunDailyAlertsAsync(day);
            Assert.Single(await NotificationsAsync(Hugo, "REVIEW_OVERDUE"));
            Assert.Single(await NotificationsAsync(Eva, "REVIEW_OVERDUE"));
        }
    }

    [Fact(DisplayName = "Escenario 4: Privacidad")]
    public async Task Scenario4_OnlyOwnNotificationsAreVisible()
    {
        var started = await StartAsync(beto);
        await ActAsync(beto, started.Advisory!.Id, "accept");
        var request = Assert.Single(await GetAsync<Notice[]>(Inbox));
        Authenticate(ana);
        var acceptance = Assert.Single(await GetAsync<Notice[]>(Inbox));
        Assert.NotEqual(request.Id, acceptance.Id);
        using var read = await client.PostAsync($"{Inbox}/{request.Id}/read", null);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Authenticate(beto);
        Assert.False(Assert.Single(await GetAsync<Notice[]>(Inbox)).IsRead);
    }
}
