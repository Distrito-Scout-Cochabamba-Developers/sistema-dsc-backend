using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Repositories;

namespace DSC.UnitTests.Application;

public class NotificationPublisherTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 15, 0, 0, TimeSpan.Zero);

    private readonly InMemoryNotifications notifications = new();
    private readonly NotificationPublisher publisher;

    public NotificationPublisherTests() =>
        publisher = new NotificationPublisher(notifications, new FixedClock(Now));

    private static NotificationMessage Message(
        string type = NotificationTypes.AdvisoryRequested,
        string text = "Ana solicitó tu asesoría.",
        string link = "/formacion/asesorias",
        string eventKey = "advisory:7:requested"
    ) => new(type, text, link, eventKey);

    [Fact]
    public async Task Publish_CreatesAnUnreadNotificationWithTheEventData()
    {
        await publisher.PublishAsync(Message(), [5]);

        var created = Assert.Single(notifications.Items);
        Assert.Equal(5, created.RecipientPersonId);
        Assert.Equal(NotificationTypes.AdvisoryRequested, created.Type);
        Assert.Equal("Ana solicitó tu asesoría.", created.Text);
        Assert.Equal("/formacion/asesorias", created.Link);
        Assert.Equal("advisory:7:requested", created.EventKey);
        Assert.Equal(Now.UtcDateTime, created.CreatedAt);
        Assert.False(created.IsRead);
    }

    [Fact]
    public async Task Publish_NotifiesEachRecipientOnceInAStableOrder()
    {
        await publisher.PublishAsync(Message(), [9, 5, 9]);

        Assert.Equal([5L, 9L], notifications.Items.Select(x => x.RecipientPersonId));
    }

    [Fact]
    public async Task Publish_WithTheSameEventKey_DoesNotRepeatTheNotification()
    {
        await publisher.PublishAsync(Message(), [5]);
        await publisher.PublishAsync(Message(text: "Otro texto"), [5, 6]);

        Assert.Equal([5L, 6L], notifications.Items.Select(x => x.RecipientPersonId));
        Assert.Equal("Ana solicitó tu asesoría.", notifications.Items[0].Text);
    }

    [Fact]
    public async Task Publish_WithoutRecipients_DoesNothing()
    {
        await publisher.PublishAsync(Message(), []);

        Assert.Empty(notifications.Items);
    }

    [Theory]
    [InlineData("UNKNOWN", "Texto", "/ruta", "clave")]
    [InlineData(NotificationTypes.LevelGranted, " ", "/ruta", "clave")]
    [InlineData(NotificationTypes.LevelGranted, "Texto", "/ruta", "")]
    [InlineData(NotificationTypes.LevelGranted, "Texto", "https://example.com", "clave")]
    [InlineData(NotificationTypes.LevelGranted, "Texto", "//example.com", "clave")]
    public async Task Publish_RejectsInvalidMessages(
        string type,
        string text,
        string link,
        string eventKey
    )
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            publisher.PublishAsync(Message(type, text, link, eventKey), [5])
        );
        Assert.Empty(notifications.Items);
    }

    [Fact]
    public async Task Publish_RejectsValuesLongerThanTheirColumns()
    {
        NotificationMessage[] tooLong =
        [
            Message(text: new string('x', Notification.TextMaxLength + 1)),
            Message(link: "/" + new string('x', Notification.LinkMaxLength)),
            Message(eventKey: new string('x', Notification.EventKeyMaxLength + 1)),
        ];

        foreach (var message in tooLong)
            await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublishAsync(message, [5]));
        Assert.Empty(notifications.Items);
    }

    [Fact]
    public void MarkAsRead_KeepsTheFirstReadDate()
    {
        var notification = Notification.Create(
            5,
            NotificationTypes.AdvisoryRequested,
            "Texto",
            "/formacion/asesorias",
            "clave",
            Now.UtcDateTime
        );

        notification.MarkAsRead(Now.UtcDateTime.AddHours(1));
        notification.MarkAsRead(Now.UtcDateTime.AddHours(2));

        Assert.True(notification.IsRead);
        Assert.Equal(Now.UtcDateTime.AddHours(1), notification.ReadAt);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class InMemoryNotifications : INotificationRepository
    {
        public List<Notification> Items { get; } = [];

        public Task AddIfAbsentAsync(Notification notification, CancellationToken cancellationToken)
        {
            if (
                !Items.Any(x =>
                    x.RecipientPersonId == notification.RecipientPersonId
                    && x.EventKey == notification.EventKey
                )
            )
                Items.Add(notification);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Notification>> ListByRecipientAsync(
            long personId,
            int limit,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<int> CountUnreadAsync(long personId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Notification?> FindForRecipientAsync(
            long id,
            long personId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
