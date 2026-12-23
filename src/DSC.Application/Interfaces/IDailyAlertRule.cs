namespace DSC.Application.Interfaces;

/// <summary>
/// Regla que el proceso diario evalúa una vez al día. Se registra con
/// <c>services.AddScoped&lt;IDailyAlertRule, MiRegla&gt;()</c>. Puede ejecutarse más de una vez el mismo día
/// (el proceso también corre al arrancar), así que debe ser idempotente: al notificar, usa una clave de
/// evento que no dependa de <c>today</c>.
/// </summary>
public interface IDailyAlertRule
{
    /// <param name="today">Fecha actual en Bolivia.</param>
    /// <param name="cancellationToken">Se cancela al detener la aplicación.</param>
    Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken);
}
