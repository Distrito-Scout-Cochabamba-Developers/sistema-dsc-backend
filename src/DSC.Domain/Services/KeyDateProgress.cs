using DSC.Domain.Enums;

namespace DSC.Domain.Services;

/// <param name="IsOverdue">Venció sin cumplirse a tiempo; se conserva aunque se haya cumplido después.</param>
public sealed record KeyDateProgress(DateOnly Date, KeyDateStatus Status, bool IsOverdue)
{
    /// <summary>Límite de un envío. Vence al día siguiente de la fecha.</summary>
    /// <param name="submittedOn">Fecha en que se hizo por primera vez ese envío, o null.</param>
    public static KeyDateProgress ForSubmission(
        DateOnly date,
        DateOnly? submittedOn,
        DateOnly today,
        int dueSoonDays
    ) =>
        submittedOn is { } day
            ? new(date, KeyDateStatus.Met, day > date)
            : new(date, Pending(date, today, dueSoonDays), today > date);

    /// <summary>Fin del ciclo: no depende de ninguna entrega, así que se cumple solo al pasar la fecha.</summary>
    public static KeyDateProgress ForCycleEnd(DateOnly date, DateOnly today, int dueSoonDays) =>
        new(
            date,
            today > date ? KeyDateStatus.Met : Pending(date, today, dueSoonDays),
            IsOverdue: false
        );

    private static KeyDateStatus Pending(DateOnly date, DateOnly today, int dueSoonDays) =>
        today > date ? KeyDateStatus.Overdue
        : today >= date.AddDays(-dueSoonDays) ? KeyDateStatus.DueSoon
        : KeyDateStatus.Upcoming;
}
