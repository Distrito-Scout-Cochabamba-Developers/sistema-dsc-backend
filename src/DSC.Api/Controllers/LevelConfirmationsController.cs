using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize(Roles = TrainingLevelConfirmationRoles.PolicyRoles)]
[Tags(OpenApiTags.Booklets)]
[Route("v1/level-confirmations")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
public class LevelConfirmationsController : ControllerBase
{
    [HttpGet("pending")]
    [EndpointSummary("Lista los cuadernillos pendientes de confirmación de nivel")]
    public async Task<ActionResult<IReadOnlyList<PendingConfirmationDto>>> Pending(
        [FromServices] ListPendingConfirmationsQueryHandler handler,
        CancellationToken ct
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.HandleAsync(ct));
    }

    [HttpPost]
    [EndpointSummary("Confirma niveles por lotes")]
    [EndpointDescription(
        "Por cada cuadernillo, CONFIRM registra el nivel y lo cierra; NOT_YET lo deja pendiente. Si uno falla, no se guarda ninguno."
    )]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ConfirmLevelsResultDto>> Confirm(
        ConfirmLevelsDto request,
        [FromServices] ConfirmLevelsCommandHandler handler,
        CancellationToken ct
    ) => Ok(await handler.HandleAsync(request, ct));
}
