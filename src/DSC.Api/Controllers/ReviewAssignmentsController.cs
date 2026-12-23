using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.ReviewCommission)]
[Route("v1")]
public class ReviewAssignmentsController(
    ListMyReviewAssignmentsQueryHandler mineHandler,
    AcceptReviewAssignmentCommandHandler acceptHandler,
    RejectReviewAssignmentCommandHandler rejectHandler
) : ControllerBase
{
    [HttpGet("me/review-assignments")]
    [EndpointSummary("Lista los cuadernillos que se me asignaron para revisar")]
    [EndpointDescription(
        "Requiere JWT con personId. Incluye todos los estados, la asignación más reciente primero. `pendingSubmissionId` es el envío en revisión y solo aparece en asignaciones vigentes."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<ReviewAssignmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ReviewAssignmentDto>>> ListMine(
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mineHandler.HandleAsync(cancellationToken));
    }

    [HttpPost("review-assignments/{id:long}/accept")]
    [EndpointSummary("Acepta revisar un cuadernillo")]
    [EndpointDescription(
        "Solo el revisor asignado. 403 si es otra persona, 404 si no existe, 409 si ya se respondió o se reemplazó."
    )]
    [ProducesResponseType(typeof(ReviewAssignmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReviewAssignmentDto>> Accept(
        [FromRoute] long id,
        CancellationToken cancellationToken
    ) => Ok(await acceptHandler.HandleAsync(id, cancellationToken));

    [HttpPost("review-assignments/{id:long}/reject")]
    [EndpointSummary("Rechaza revisar un cuadernillo")]
    [EndpointDescription(
        "Solo el revisor asignado. Se asigna al siguiente candidato, sin volver a considerar a quien rechazó; sin candidatos se avisa al Responsable de Formación Distrital. 409 si ya se respondió o se reemplazó."
    )]
    [ProducesResponseType(typeof(ReviewAssignmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReviewAssignmentDto>> Reject(
        [FromRoute] long id,
        CancellationToken cancellationToken
    ) => Ok(await rejectHandler.HandleAsync(id, cancellationToken));
}
