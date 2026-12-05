using DSC.Domain.Entities;

namespace DSC.Domain.Services;

public static class TimeProviderExtensions
{
    /// <summary>Fecha actual en Bolivia.</summary>
    public static DateOnly GetBoliviaToday(this TimeProvider clock) =>
        DateOnly.FromDateTime(
            clock.GetUtcNow().ToOffset(TrainingModuleSession.BoliviaOffset).DateTime
        );
}
