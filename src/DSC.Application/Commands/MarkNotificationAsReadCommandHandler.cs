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
        var found = await repository.MarkAsReadAsync(
            id,
            personId,
            clock.GetUtcNow().UtcDateTime,
            cancellationToken
        );
        if (!found)
            throw new NotificationNotFoundException();
    }
}
