using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.BranchHistory)]
[Route("v1/me/branch-history")]
public class BranchHistoryController(
    GetMyBranchHistoryQueryHandler getHandler,
    CreateBranchRecordCommandHandler createHandler,
    UpdateBranchRecordCommandHandler updateHandler,
    CloseBranchRecordCommandHandler closeHandler
) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Obtiene mi historial de rama")]
    [EndpointDescription(
        "Requiere JWT con personId. Rama actual (registro principal vigente) y registros: vigentes primero, luego por fecha de inicio descendente."
    )]
    [ProducesResponseType(typeof(BranchHistoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<BranchHistoryDto>> Get(CancellationToken cancellationToken) =>
        Ok(await getHandler.HandleAsync(cancellationToken));

    [HttpPost]
    [EndpointSummary("Agrega un registro a mi historial de rama")]
    [EndpointDescription(
        "Requiere JWT con personId. Inicio y fin no futuros (Bolivia), fin no anterior al inicio; solo un registro principal vigente."
    )]
    [ProducesResponseType(typeof(BranchRecordDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BranchRecordDto>> Create(
        [FromBody] WriteBranchRecordDto request,
        CancellationToken cancellationToken
    )
    {
        var created = await createHandler.HandleAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), null, created);
    }

    [HttpPut("{id:long}")]
    [EndpointSummary("Corrige un registro de mi historial de rama")]
    [EndpointDescription(
        "Requiere JWT con personId. Mismas reglas que el alta; 403 si el registro pertenece a otra persona."
    )]
    [ProducesResponseType(typeof(BranchRecordDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BranchRecordDto>> Update(
        [FromRoute] long id,
        [FromBody] WriteBranchRecordDto request,
        CancellationToken cancellationToken
    ) => Ok(await updateHandler.HandleAsync(id, request, cancellationToken));

    [HttpPost("{id:long}/close")]
    [EndpointSummary("Cierra un registro de mi historial de rama")]
    [EndpointDescription(
        "Requiere JWT con personId. Fecha de fin no anterior al inicio ni futura (Bolivia); 403 si el registro pertenece a otra persona."
    )]
    [ProducesResponseType(typeof(BranchRecordDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BranchRecordDto>> Close(
        [FromRoute] long id,
        [FromBody] CloseBranchRecordDto request,
        CancellationToken cancellationToken
    ) => Ok(await closeHandler.HandleAsync(id, request, cancellationToken));
}
