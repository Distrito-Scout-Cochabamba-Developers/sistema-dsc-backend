using DSC.Application.Commands;
using DSC.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.ReviewCommission)]
[Route("v1/submissions/{id:long}")]
public class SubmissionReviewsController(ReviewSubmissionCommandHandler reviewHandler)
    : ControllerBase
{
    [HttpPost("review")]
    [EndpointSummary("Termina la revisión de un envío")]
    [EndpointDescription(
        "Solo el revisor vigente que aceptó su asignación. `result` es `OBSERVED` o `APPROVED`; el primer envío solo admite "
            + "`OBSERVED`, que exige al menos una observación. Avisa al asesor y al dirigente. 400 si el resultado o una "
            + "observación no es válida o su archivo no es de este envío; 409 si la asignación está pendiente o el envío ya se revisó."
    )]
    [ProducesResponseType(typeof(SubmissionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SubmissionDto>> Review(
        [FromRoute] long id,
        [FromBody] ReviewSubmissionRequest request,
        CancellationToken cancellationToken
    ) => Ok(await reviewHandler.HandleAsync(id, request, cancellationToken));
}
