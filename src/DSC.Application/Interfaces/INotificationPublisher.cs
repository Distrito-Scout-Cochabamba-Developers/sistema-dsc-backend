namespace DSC.Application.Interfaces;

/// <param name="Type">Código de <see cref="DSC.Domain.Enums.NotificationTypes"/>.</param>
/// <param name="Text">Texto que lee el destinatario.</param>
/// <param name="Link">Ruta interna del frontend, por ejemplo <c>/formacion/asesorias</c>.</param>
/// <param name="EventKey">
/// Identifica el evento de forma estable, por ejemplo <c>advisory:7:requested</c>. Si el evento puede
/// volver a ocurrir sobre el mismo elemento, la clave debe distinguir cada ocurrencia.
/// </param>
public sealed record NotificationMessage(string Type, string Text, string Link, string EventKey);

/// <summary>
/// Publica notificaciones dentro del sistema. Se une a la transacción ambiente de
/// <see cref="IUnitOfWork"/>; repetir una clave de evento para el mismo destinatario no falla ni la aborta.
/// </summary>
public interface INotificationPublisher
{
    Task PublishAsync(
        NotificationMessage message,
        IReadOnlyCollection<long> recipientPersonIds,
        CancellationToken cancellationToken = default
    );
}
