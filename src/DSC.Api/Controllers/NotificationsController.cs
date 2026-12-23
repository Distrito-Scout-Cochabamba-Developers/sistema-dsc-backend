using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.Notifications)]
[Route("v1/me/notifications")]
public class NotificationsController(
    ListMyNotificationsQueryHandler listHandler,
    CountMyUnreadNotificationsQueryHandler countHandler,
    MarkNotificationAsReadCommandHandler readHandler
) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Lista mis notificaciones")]
    [EndpointDescription(
        "Requiere JWT con personId. Más recientes primero; limit de 1 a 100, 20 por defecto. Para la página siguiente, beforeId es el id de la última recibida; 404 si no existe o es de otra persona."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<NotificationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> List(
        CancellationToken cancellationToken,
        [FromQuery] int limit = ListMyNotificationsQueryHandler.DefaultLimit,
        [FromQuery] long? beforeId = null
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await listHandler.HandleAsync(limit, beforeId, cancellationToken));
    }

    [HttpGet("unread-count")]
    [EndpointSummary("Cuenta mis notificaciones no leídas")]
    [EndpointDescription("Requiere JWT con personId.")]
    [ProducesResponseType(typeof(UnreadNotificationsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<UnreadNotificationsDto>> CountUnread(
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await countHandler.HandleAsync(cancellationToken));
    }

    [HttpPost("{id:long}/read")]
    [EndpointSummary("Marca una notificación mía como leída")]
    [EndpointDescription(
        "Requiere JWT con personId. Repetir la operación no cambia nada; 404 si no existe o es de otra persona."
    )]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkAsRead(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        await readHandler.HandleAsync(id, cancellationToken);
        return NoContent();
    }
}
