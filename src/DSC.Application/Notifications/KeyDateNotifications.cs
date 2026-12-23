using System.Globalization;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;

namespace DSC.Application.Notifications;

public enum KeyDateKind
{
    CycleEnd,
    SecondSubmission,
    ThirdSubmission,
}

/// <summary>Recordatorios de las fechas clave. Cada fecha se avisa una vez por vencer y una vez vencida.</summary>
public static class KeyDateNotifications
{
    public static NotificationMessage ToLeader(
        Booklet booklet,
        KeyDateKind kind,
        DateOnly date,
        KeyDateReminder reminder
    ) => Create(booklet, kind, date, reminder, $"tu cuadernillo {booklet.TrainingLevel.Code}");

    public static NotificationMessage ToAdvisor(
        Booklet booklet,
        KeyDateKind kind,
        DateOnly date,
        KeyDateReminder reminder
    ) =>
        Create(
            booklet,
            kind,
            date,
            reminder,
            $"el cuadernillo {booklet.TrainingLevel.Code} de {booklet.Leader.FullName}"
        );

    private static NotificationMessage Create(
        Booklet booklet,
        KeyDateKind kind,
        DateOnly date,
        KeyDateReminder reminder,
        string bookletName
    )
    {
        var (name, key) = kind switch
        {
            KeyDateKind.CycleEnd => ("el fin del ciclo", "cycle-end"),
            KeyDateKind.SecondSubmission => ("el límite del segundo envío", "second-submission"),
            KeyDateKind.ThirdSubmission => ("el límite del tercer envío", "third-submission"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
        var day = date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var (type, text, suffix) = reminder switch
        {
            KeyDateReminder.DueSoon => (
                NotificationTypes.KeyDateDueSoon,
                $"Se acerca una fecha clave: {name} para {bookletName} es el {day}.",
                "due-soon"
            ),
            KeyDateReminder.Overdue => (
                NotificationTypes.KeyDateOverdue,
                $"Venció una fecha clave: {name} para {bookletName} fue el {day}.",
                "overdue"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(reminder), reminder, null),
        };
        return new(
            type,
            text,
            $"/formacion/cuadernillo/{booklet.Id}/envios",
            $"booklet:{booklet.Id}:key-date:{key}:{suffix}"
        );
    }
}
