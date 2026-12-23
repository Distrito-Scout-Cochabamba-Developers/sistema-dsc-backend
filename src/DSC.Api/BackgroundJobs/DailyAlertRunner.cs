using DSC.Application.Interfaces;
using DSC.Domain.Services;

namespace DSC.Api.BackgroundJobs;

/// <summary>Evalúa las reglas diarias registradas; el fallo de una no detiene a las otras.</summary>
public class DailyAlertRunner(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<DailyAlertRunner> logger
)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var today = clock.GetBoliviaToday();
        int count;
        await using (var scope = scopeFactory.CreateAsyncScope())
            count = scope.ServiceProvider.GetServices<IDailyAlertRule>().Count();

        for (var index = 0; index < count; index++)
            await EvaluateAsync(index, today, cancellationToken);
    }

    // Un scope por regla: los cambios sin guardar de una regla fallida no pasan a la siguiente.
    private async Task EvaluateAsync(int index, DateOnly today, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var rule = scope.ServiceProvider.GetServices<IDailyAlertRule>().ElementAt(index);
        try
        {
            await rule.EvaluateAsync(today, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Falló la regla diaria {Rule} del {Today}.", rule.GetType(), today);
        }
    }
}
