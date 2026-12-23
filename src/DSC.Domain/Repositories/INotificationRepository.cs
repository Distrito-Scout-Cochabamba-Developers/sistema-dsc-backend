using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface INotificationRepository
{
    /// <summary>Inserta la notificación, o no hace nada si el destinatario ya tiene esa clave de evento.</summary>
    Task AddIfAbsentAsync(Notification notification, CancellationToken cancellationToken);
}
