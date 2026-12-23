using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class ListMyNotificationsQueryHandler(
    INotificationRepository repository,
    ICurrentUser currentUser
)
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;

    public async Task<IReadOnlyList<NotificationDto>> HandleAsync(
        int limit = DefaultLimit,
        long? beforeId = null,
        CancellationToken cancellationToken = default
    )
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        if (limit is < 1 or > MaxLimit)
            throw new InvalidNotificationLimitException(MaxLimit);

        var notifications =
            await repository.ListByRecipientAsync(personId, limit, beforeId, cancellationToken)
            ?? throw new NotificationNotFoundException();
        return notifications.Select(NotificationDto.From).ToList();
    }
}

public class CountMyUnreadNotificationsQueryHandler(
    INotificationRepository repository,
    ICurrentUser currentUser
)
{
    public async Task<UnreadNotificationsDto> HandleAsync(
        CancellationToken cancellationToken = default
    )
    {
        var personId = currentUser.PersonId ?? throw new ResourceAccessDeniedException();
        return new(await repository.CountUnreadAsync(personId, cancellationToken));
    }
}
