namespace DSC.Domain.Services;

public enum KeyDateReminder
{
    DueSoon,
    Overdue,
}

/// <summary>Decide qué recordatorio corresponde hoy a una fecha clave, solo por su fecha.</summary>
public static class KeyDateReminderPolicy
{
    /// <summary>
    /// Días tras el vencimiento en que aún se avisa: recupera las corridas perdidas sin avisar de fechas
    /// que vencieron hace mucho.
    /// </summary>
    public const int OverdueReminderDays = 30;

    public static KeyDateReminder? For(DateOnly date, DateOnly today, int dueSoonDays)
    {
        var (from, to) = RemindableDates(today, dueSoonDays);
        if (date < from || date > to)
            return null;
        return today > date ? KeyDateReminder.Overdue : KeyDateReminder.DueSoon;
    }

    /// <summary>Fechas clave, ambas incluidas, que hoy tienen recordatorio.</summary>
    public static (DateOnly From, DateOnly To) RemindableDates(DateOnly today, int dueSoonDays) =>
        (today.AddDays(-OverdueReminderDays), today.AddDays(dueSoonDays));
}
