using DSC.Domain.Entities;

namespace DSC.Domain.Services;

public static class TimeProviderExtensions
{
    /// <summary>Fecha actual en Bolivia.</summary>
    public static DateOnly GetBoliviaToday(this TimeProvider clock) =>
        clock.GetUtcNow().UtcDateTime.ToBoliviaDate();

    /// <summary>Hora UTC en que empieza el día en Bolivia.</summary>
    public static DateTime ToBoliviaDayStartUtc(this DateOnly date) =>
        date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) - TrainingModuleSession.BoliviaOffset;

    /// <summary>Fecha en Bolivia de una hora UTC.</summary>
    public static DateOnly ToBoliviaDate(this DateTime utc) =>
        DateOnly.FromDateTime(utc + TrainingModuleSession.BoliviaOffset);
}
