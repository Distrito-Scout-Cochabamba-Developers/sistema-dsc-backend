using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface INotificationRepository
{
    /// <summary>Inserta la notificación, o no hace nada si el destinatario ya tiene esa clave de evento.</summary>
    Task AddIfAbsentAsync(Notification notification, CancellationToken cancellationToken);

    /// <summary>
    /// Más recientes primero. Con <paramref name="beforeId"/>, solo las que siguen a esa notificación en ese
    /// orden; <c>null</c> si no existe o es de otra persona.
    /// </summary>
    Task<IReadOnlyList<Notification>?> ListByRecipientAsync(
        long personId,
        int limit,
        long? beforeId,
        CancellationToken cancellationToken
    );

    Task<int> CountUnreadAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    /// Conserva la primera fecha de lectura, aun con peticiones simultáneas. Devuelve <c>false</c> si la
    /// notificación no existe o es de otra persona.
    /// </summary>
    Task<bool> MarkAsReadAsync(
        long id,
        long personId,
        DateTime readAtUtc,
        CancellationToken cancellationToken
    );
}
