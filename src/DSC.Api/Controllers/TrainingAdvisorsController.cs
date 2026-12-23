using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.Booklets)]
[Route("v1/training-advisors")]
public class TrainingAdvisorsController(ListEligibleTrainingAdvisorsQueryHandler listHandler)
    : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Lista los Asesores Personales de Formación elegibles")]
    [EndpointDescription(
        "Devuelve los dirigentes con los niveles vigentes ASESOR_PERSONAL_FORMACION e IM III, de cualquier grupo scout y excluyendo al propio dirigente autenticado. "
            + "`search` opcional filtra por nombre sin distinguir mayúsculas ni tildes."
    )]
    [ProducesResponseType(
        typeof(IReadOnlyList<EligibleTrainingAdvisorDto>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<EligibleTrainingAdvisorDto>>> List(
        [FromQuery] string? search,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await listHandler.HandleAsync(search, cancellationToken));
    }
}
