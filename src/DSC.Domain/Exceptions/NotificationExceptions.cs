namespace DSC.Domain.Exceptions;

public sealed class NotificationNotFoundException()
    : KeyNotFoundException("La notificación no existe.");

public sealed class InvalidNotificationLimitException(int max)
    : DomainException($"El límite debe estar entre 1 y {max}.");
