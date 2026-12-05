using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.TrainingHistory)]
[Route("v1/training-history/leaders")]
public class TrainingHistoryLeadersController(
    SearchTrainingHistoryLeadersQueryHandler searchHandler
) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Busca dirigentes para consultar su historial formativo")]
    [EndpointDescription(
        "Solo Secretaría Distrital, Responsable de Formación Distrital y Coordinador de Adultos en el Escultismo. "
            + "`search` (mínimo 3 caracteres) coincide por prefijo del Carnet de Identidad o por nombre (contiene, sin distinguir mayúsculas ni tildes). "
            + "Incluye dirigentes sin cuenta activa. `limit` por defecto 10, máximo 50. 400 si la búsqueda es corta; 403 para otros roles."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<LeaderSearchResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<LeaderSearchResultDto>>> Search(
        [FromQuery] string? search,
        [FromQuery] int? limit,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        var results = await searchHandler.HandleAsync(
            new SearchTrainingHistoryLeadersQuery(search, limit),
            cancellationToken
        );
        return Ok(results);
    }
}
