using DSC.Domain.Entities;

namespace DSC.Application.DTOs;

public sealed record NotificationDto(
    long Id,
    string Type,
    string Text,
    string Link,
    DateTime CreatedAt,
    bool IsRead
)
{
    public static NotificationDto From(Notification notification) =>
        new(
            notification.Id,
            notification.Type,
            notification.Text,
            notification.Link,
            notification.CreatedAt,
            notification.IsRead
        );
}

public sealed record UnreadNotificationsDto(int UnreadCount);
