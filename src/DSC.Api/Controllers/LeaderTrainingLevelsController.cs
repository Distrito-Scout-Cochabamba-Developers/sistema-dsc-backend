using DSC.Api.Conventions;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.TrainingLevels)]
[Route("v1/leaders/{personId:long}")]
public class LeaderTrainingLevelsController(
    GetLeaderTrainingLevelsQueryHandler levelsHandler,
    GetTrainingAdvisorEligibilityQueryHandler eligibilityHandler,
    RegisterTrainingLevelCommandHandler registerHandler,
    WithdrawTrainingLevelCommandHandler withdrawHandler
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

    [HttpPost("training-levels")]
    [TrainingLevelGranterOnly]
    [EndpointSummary("Registra a mano un nivel de formación ya obtenido")]
    [EndpointDescription(
        "DISTRICT_TRAINING_MANAGER o ADULT_RESOURCES_COORDINATOR. Nivel activo de cualquier línea y fecha de obtención no futura en Bolivia; "
            + "`certificateFileId` opcional, de un archivo `TRAINING_LEVEL_CERTIFICATE` subido por quien registra. "
            + "400 si la fecha, el nivel o el certificado no valen; 403 para otros roles; 404 si el dirigente no existe; "
            + "409 si ya tiene vigente el nivel o el certificado ya se usó."
    )]
    [ProducesResponseType(typeof(LeaderTrainingLevelDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LeaderTrainingLevelDto>> Register(
        [FromRoute] long personId,
        [FromBody] RegisterTrainingLevelDto request,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        var created = await registerHandler.HandleAsync(personId, request, cancellationToken);
        return Created($"/api/v1/leaders/{personId}/training-levels", created);
    }

    [HttpPost("training-levels/{id:long}/withdrawal")]
    [TrainingLevelGranterOnly]
    [EndpointSummary("Retira un nivel de formación vigente")]
    [EndpointDescription(
        "DISTRICT_TRAINING_MANAGER o ADULT_RESOURCES_COORDINATOR. Exige motivo (hasta 255 caracteres) y guarda quién y cuándo; "
            + "el nivel se conserva en la lista y deja de contar para la elegibilidad. 400 sin motivo o demasiado largo; "
            + "403 para otros roles; 404 si no existe el dirigente o el nivel no es suyo; 409 si ya estaba retirado."
    )]
    [ProducesResponseType(typeof(LeaderTrainingLevelDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LeaderTrainingLevelDto>> Withdraw(
        [FromRoute] long personId,
        [FromRoute] long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] WithdrawTrainingLevelDto? request,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await withdrawHandler.HandleAsync(personId, id, request, cancellationToken));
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
