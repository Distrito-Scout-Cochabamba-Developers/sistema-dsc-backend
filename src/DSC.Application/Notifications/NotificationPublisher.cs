using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Repositories;

namespace DSC.Application.Notifications;

public class NotificationPublisher(INotificationRepository repository, TimeProvider clock)
    : INotificationPublisher
{
    public async Task PublishAsync(
        NotificationMessage message,
        IReadOnlyCollection<long> recipientPersonIds,
        CancellationToken cancellationToken = default
    )
    {
        var now = clock.GetUtcNow().UtcDateTime;

        // Orden fijo: dos transacciones con los mismos destinatarios no se bloquean entre sí.
        foreach (var personId in recipientPersonIds.Distinct().Order())
            await repository.AddIfAbsentAsync(
                Notification.Create(
                    personId,
                    message.Type,
                    message.Text,
                    message.Link,
                    message.EventKey,
                    now
                ),
                cancellationToken
            );
    }
}
