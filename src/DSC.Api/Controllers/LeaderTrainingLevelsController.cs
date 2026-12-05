using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.TrainingLevels)]
[Route("v1/leaders/{personId:long}")]
public class LeaderTrainingLevelsController(
    GetLeaderTrainingLevelsQueryHandler levelsHandler,
    GetTrainingAdvisorEligibilityQueryHandler eligibilityHandler
) : ControllerBase
{
    [HttpGet("training-levels")]
    [EndpointSummary("Lista los niveles de formación otorgados a un dirigente")]
    [EndpointDescription(
        "El propio dirigente o DISTRICT_SECRETARY, DISTRICT_TRAINING_MANAGER, ADULT_RESOURCES_COORDINATOR. "
            + "Vigentes y retirados con su origen (MANUAL_REGISTRATION o LEVEL_CONFIRMATION), quién lo otorgó y, si se retiró, motivo, quién y cuándo. "
            + "Vigentes primero, luego por fecha de obtención descendente. 403 para otros (sin revelar si existe); 404 si el dirigente no existe."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<LeaderTrainingLevelDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<LeaderTrainingLevelDto>>> List(
        [FromRoute] long personId,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await levelsHandler.HandleAsync(personId, cancellationToken));
    }

    [HttpGet("training-advisor-eligibility")]
    [EndpointSummary("Indica si un dirigente es elegible como Asesor Personal de Formación")]
    [EndpointDescription(
        "Mismo acceso que training-levels. Elegible si tiene vigentes los niveles ASESOR_PERSONAL_FORMACION e IM III; los retirados no cuentan. "
            + "missingLevelCodes lista los que faltan. Requisito también para la Comisión Revisora."
    )]
    [ProducesResponseType(typeof(TrainingAdvisorEligibilityDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingAdvisorEligibilityDto>> GetAdvisorEligibility(
        [FromRoute] long personId,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await eligibilityHandler.HandleAsync(personId, cancellationToken));
    }
}
