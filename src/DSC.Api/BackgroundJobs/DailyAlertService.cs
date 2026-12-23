using DSC.Domain.Entities;

namespace DSC.Api.BackgroundJobs;

/// <summary>
/// Ejecuta las reglas diarias al arrancar, por si el servidor estuvo apagado a la hora prevista, y luego
/// cada día a las 06:00 de Bolivia.
/// </summary>
public class DailyAlertService(
    DailyAlertRunner runner,
    TimeProvider clock,
    ILogger<DailyAlertService> logger
) : BackgroundService
{
    private static readonly TimeSpan RunAt = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await runner.RunAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // Una excepción sin capturar aquí detendría toda la API.
                logger.LogError(ex, "Falló el proceso diario de alertas.");
            }

            await Task.Delay(UntilNextRun(), clock, stoppingToken);
        }
    }

    private TimeSpan UntilNextRun()
    {
        var now = clock.GetUtcNow().ToOffset(TrainingModuleSession.BoliviaOffset);
        var wait = RunAt - now.TimeOfDay;
        return wait > TimeSpan.Zero ? wait : wait + TimeSpan.FromDays(1);
    }
}
