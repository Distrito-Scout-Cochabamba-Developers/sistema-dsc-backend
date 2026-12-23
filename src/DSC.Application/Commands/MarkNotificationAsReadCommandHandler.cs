using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class MarkNotificationAsReadCommandHandler(
    INotificationRepository repository,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public async Task HandleAsync(long id, CancellationToken cancellationToken = default)
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();

        // Buscar por destinatario: una notificación ajena responde igual que una inexistente.
        var notification =
            await repository.FindForRecipientAsync(id, personId, cancellationToken)
            ?? throw new NotificationNotFoundException();

        notification.MarkAsRead(clock.GetUtcNow().UtcDateTime);
        await repository.SaveChangesAsync(cancellationToken);
    }
}
