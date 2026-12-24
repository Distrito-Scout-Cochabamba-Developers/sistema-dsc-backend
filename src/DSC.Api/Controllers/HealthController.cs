using DSC.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Route("api/health")]
public class HealthController(IDatabaseHealthQuery database) : ControllerBase
{
    /// <summary>
    /// Verifica el estado de salud de la API y la conectividad con la base de datos.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CheckHealth(CancellationToken cancellationToken)
    {
        var isDbConnected = false;
        string? dbProvider = null;
        string? errorMessage = null;

        try
        {
            dbProvider = database.Provider;
            isDbConnected = await database.CanConnectAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }

        var response = new
        {
            Status = isDbConnected ? "Healthy" : "Degraded",
            Timestamp = DateTime.UtcNow,
            Database = new
            {
                Provider = dbProvider,
                CanConnect = isDbConnected,
                Error = errorMessage,
            },
        };

        if (!isDbConnected)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, response);

        return Ok(response);
    }

    /// <summary>
    /// Diagnóstico rápido de tablas y conteo de registros en el catálogo de módulos.
    /// </summary>
    [HttpGet("db-check")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> DiagnosticCheck(CancellationToken cancellationToken)
    {
        try
        {
            var canConnect = await database.CanConnectAsync(cancellationToken);
            if (!canConnect)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { Status = "Error", Message = "No se puede conectar a la base de datos." }
                );
            }

            var catalogSummary = await database.CountCatalogsAsync(cancellationToken);

            return Ok(
                new
                {
                    Status = "Connected",
                    Provider = database.Provider,
                    CatalogSummary = catalogSummary,
                }
            );
        }
        catch (Exception ex)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { Status = "Exception", Error = ex.Message }
            );
        }
    }
}
