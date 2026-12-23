using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface INotificationRepository
{
    /// <summary>Inserta la notificación, o no hace nada si el destinatario ya tiene esa clave de evento.</summary>
    Task AddIfAbsentAsync(Notification notification, CancellationToken cancellationToken);

    /// <summary>Más recientes primero.</summary>
    Task<IReadOnlyList<Notification>> ListByRecipientAsync(
        long personId,
        int limit,
        CancellationToken cancellationToken
    );

    Task<int> CountUnreadAsync(long personId, CancellationToken cancellationToken);

    Task<Notification?> FindForRecipientAsync(
        long id,
        long personId,
        CancellationToken cancellationToken
    );

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
