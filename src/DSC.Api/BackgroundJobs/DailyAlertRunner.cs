using DSC.Application.Interfaces;
using DSC.Domain.Services;

namespace DSC.Api.BackgroundJobs;

/// <summary>
/// Evalúa las reglas diarias registradas; el fallo de una, incluso al construirla, no detiene a las otras.
/// </summary>
/// <remarks>
/// Recorre los registros en lugar de usar <c>GetServices&lt;IDailyAlertRule&gt;()</c>, que construye todas
/// las reglas juntas y falla entero si una no puede crearse.
/// </remarks>
public class DailyAlertRunner(
    IServiceCollection registrations,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<DailyAlertRunner> logger
)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var today = clock.GetBoliviaToday();
        foreach (var registration in registrations)
            if (registration.ServiceType == typeof(IDailyAlertRule) && !registration.IsKeyedService)
                await EvaluateAsync(registration, today, cancellationToken);
    }

    // Un scope por regla: los cambios sin guardar de una regla fallida no pasan a la siguiente.
    private async Task EvaluateAsync(
        ServiceDescriptor registration,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await Create(registration, scope.ServiceProvider)
                .EvaluateAsync(today, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Falló la regla diaria {Rule} del {Today}.",
                registration.ImplementationType?.Name ?? registration.ToString(),
                today
            );
        }
    }

    private static IDailyAlertRule Create(
        ServiceDescriptor registration,
        IServiceProvider services
    ) =>
        (IDailyAlertRule)(
            registration.ImplementationInstance
            ?? registration.ImplementationFactory?.Invoke(services)
            ?? ActivatorUtilities.CreateInstance(services, registration.ImplementationType!)
        );
}
