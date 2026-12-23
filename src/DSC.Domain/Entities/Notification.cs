using DSC.Domain.Enums;

namespace DSC.Domain.Entities;

/// <summary>Aviso dentro del sistema. La clave de evento es única por destinatario.</summary>
public class Notification
{
    public const int TypeMaxLength = 40;
    public const int TextMaxLength = 500;
    public const int LinkMaxLength = 300;
    public const int EventKeyMaxLength = 200;

    public long Id { get; private set; }
    public long RecipientPersonId { get; private set; }
    public string Type { get; private set; } = null!;
    public string Text { get; private set; } = null!;
    public string Link { get; private set; } = null!;
    public string EventKey { get; private set; } = null!;
    public DateTime CreatedAt { get; private set; }
    public DateTime? ReadAt { get; private set; }

    public bool IsRead => ReadAt is not null;

    public Person Recipient { get; set; } = null!;

    private Notification() { }

    public static Notification Create(
        long recipientPersonId,
        string type,
        string text,
        string link,
        string eventKey,
        DateTime createdAtUtc
    )
    {
        if (!NotificationTypes.All.Contains(type))
            throw new ArgumentException($"Tipo de notificación desconocido: '{type}'.");
        Require(text, TextMaxLength, "texto");
        Require(link, LinkMaxLength, "enlace");
        Require(eventKey, EventKeyMaxLength, "clave de evento");
        if (!link.StartsWith('/') || link.StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException("El enlace debe ser una ruta interna del frontend.");

        return new Notification
        {
            RecipientPersonId = recipientPersonId,
            Type = type,
            Text = text,
            Link = link,
            EventKey = eventKey,
            CreatedAt = createdAtUtc,
        };
    }

    public void MarkAsRead(DateTime readAtUtc) => ReadAt ??= readAtUtc;

    private static void Require(string value, int maxLength, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
            throw new ArgumentException(
                $"La notificación requiere {name} de hasta {maxLength} caracteres."
            );
    }
}
