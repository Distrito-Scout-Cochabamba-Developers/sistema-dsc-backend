using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.TrainingHistory)]
public class TrainingHistoryController(GetTrainingHistoryQueryHandler handler) : ControllerBase
{
    private const string Description =
        "Niveles vigentes con fecha y origen (MANUAL_REGISTRATION o LEVEL_CONFIRMATION) y módulos: uno por evaluación del sistema (SYSTEM) "
        + "y uno por registro manual (MANUAL_REGISTRATION, con quién lo registró y certificado). Cada módulo indica líneas, MANDATORY si es "
        + "obligatorio en algún nivel de sus líneas (si no VOLUNTARY), fecha de aprobación, si hoy (Bolivia) es presentable y el nivel en que se usó. "
        + "Por fecha de aprobación descendente, no aprobados al final. taughtModules: módulos en los que es disertante, "
        + "con sesiones ya dictadas y por dictar (incluida hoy), sin las canceladas. "
        + "roverProgrammings incluye las programaciones como Rover sin cuenta con asistencia por sesión.";

    [HttpGet("v1/me/training-history")]
    [EndpointSummary("Obtiene mi historial formativo")]
    [EndpointDescription(
        "Requiere JWT con personId de un dirigente; 404 si la sesión no tiene dirigente asociado. "
            + Description
    )]
    [ProducesResponseType(typeof(TrainingHistoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingHistoryDto>> GetMine(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.HandleMineAsync(cancellationToken));
    }

    [HttpGet("v1/leaders/{personId:long}/training-history")]
    [EndpointSummary("Obtiene el historial formativo de un dirigente")]
    [EndpointDescription(
        "El propio dirigente o DISTRICT_SECRETARY, DISTRICT_TRAINING_MANAGER, ADULT_RESOURCES_COORDINATOR. "
            + "403 para otros (sin revelar si existe); 404 si el dirigente no existe. "
            + Description
    )]
    [ProducesResponseType(typeof(TrainingHistoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingHistoryDto>> Get(
        [FromRoute] long personId,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.HandleAsync(personId, cancellationToken));
    }
}
