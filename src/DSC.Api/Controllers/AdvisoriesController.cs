using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.Booklets)]
public class AdvisoriesController(
    ListMyAdvisoriesQueryHandler mineHandler,
    ListAdvisoriesQueryHandler listHandler,
    AcceptAdvisoryCommandHandler acceptHandler,
    RejectAdvisoryCommandHandler rejectHandler,
    TerminateAdvisoryCommandHandler terminateHandler
) : ControllerBase
{
    [HttpGet("v1/me/advisories")]
    [EndpointSummary("Lista las solicitudes de asesoría y los vínculos en los que soy el asesor")]
    [EndpointDescription(
        "Requiere JWT con personId. Incluye todos los estados; la solicitud más reciente primero. `nextSubmission` es "
            + "el envío que puedo hacer ahora; es null si el vínculo no está ACCEPTED, el cuadernillo no está "
            + "IN_PROGRESS, hay un envío en revisión o el dirigente debe registrar o actualizar su rama."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<MyAdvisoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<MyAdvisoryDto>>> ListMine(
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mineHandler.HandleAsync(cancellationToken));
    }

    [HttpGet("v1/advisories")]
    [Authorize(Roles = BookletSupervisionRoles.PolicyRoles)]
    [EndpointSummary("Lista todos los vínculos de asesoría con su historial")]
    [EndpointDescription(
        "DISTRICT_TRAINING_MANAGER o ADULT_RESOURCES_COORDINATOR. `bookletId` opcional limita a un cuadernillo."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<AdvisoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AdvisoryDto>>> List(
        [FromQuery] long? bookletId,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await listHandler.HandleAsync(bookletId, cancellationToken));
    }

    [HttpPost("v1/advisories/{id:long}/accept")]
    [EndpointSummary("Acepta una solicitud de asesoría")]
    [EndpointDescription(
        "Solo el asesor solicitado. El cuadernillo pasa a IN_PROGRESS y se notifica al dirigente; 409 si ya se respondió. "
            + "Si ya no tiene vigentes IM III y Asesor Personal de Formación, la solicitud pasa a CANCELLED, se notifica "
            + "al dirigente, que puede elegir a otro, y responde 409."
    )]
    [ProducesResponseType(typeof(AdvisoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdvisoryDto>> Accept(
        [FromRoute] long id,
        CancellationToken cancellationToken
    ) => Ok(await acceptHandler.HandleAsync(id, cancellationToken));

    [HttpPost("v1/advisories/{id:long}/reject")]
    [EndpointSummary("Rechaza una solicitud de asesoría")]
    [EndpointDescription(
        "Solo el asesor solicitado. Se notifica al dirigente, que puede elegir a otro; 409 si ya se respondió."
    )]
    [ProducesResponseType(typeof(AdvisoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdvisoryDto>> Reject(
        [FromRoute] long id,
        CancellationToken cancellationToken
    ) => Ok(await rejectHandler.HandleAsync(id, cancellationToken));

    [HttpPost("v1/advisories/{id:long}/terminate")]
    [EndpointSummary("Termina un vínculo de asesoría")]
    [EndpointDescription(
        "El dirigente o el asesor, con motivo opcional de hasta 500 caracteres. Se notifica a la otra parte y el "
            + "cuadernillo vuelve a AWAITING_ADVISOR, salvo que ya tenga el tercer envío aprobado; 409 si el vínculo no está activo."
    )]
    [ProducesResponseType(typeof(AdvisoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdvisoryDto>> Terminate(
        [FromRoute] long id,
        [FromBody] TerminateAdvisoryDto? request,
        CancellationToken cancellationToken
    ) => Ok(await terminateHandler.HandleAsync(id, request, cancellationToken));
}
