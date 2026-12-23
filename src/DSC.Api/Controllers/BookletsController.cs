using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.Booklets)]
public class BookletsController(
    GetMyBookletsQueryHandler mineHandler,
    GetBookletQueryHandler getHandler,
    StartBookletCommandHandler startHandler,
    RequestAdvisoryCommandHandler requestAdvisoryHandler
) : ControllerBase
{
    [HttpGet("v1/me/booklets")]
    [EndpointSummary("Obtiene mis cuadernillos y si puedo iniciar otro")]
    [EndpointDescription(
        "Requiere JWT con personId de un dirigente. El nivel lo determina el sistema; si no puede iniciar, "
            + "blockedReason es LEVEL_COMPLETED, THIRD_SUBMISSION_REQUIRED o BOOKLET_ACTIVE."
    )]
    [ProducesResponseType(typeof(MyBookletsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MyBookletsDto>> GetMine(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mineHandler.HandleAsync(cancellationToken));
    }

    [HttpPost("v1/me/booklets")]
    [EndpointSummary("Inicia mi cuadernillo y solicita asesor")]
    [EndpointDescription(
        "Crea el cuadernillo en AWAITING_ADVISOR y notifica al Asesor Personal de Formación elegido. "
            + "400 si no es elegible; 409 si el nivel ya está completo o hay un cuadernillo activo."
    )]
    [ProducesResponseType(typeof(BookletDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BookletDto>> Start(
        [FromBody] ChooseAdvisorDto request,
        CancellationToken cancellationToken
    )
    {
        var booklet = await startHandler.HandleAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = booklet.Id }, booklet);
    }

    [HttpGet("v1/booklets/{id:long}")]
    [EndpointSummary("Obtiene un cuadernillo")]
    [EndpointDescription(
        "Su dirigente, su asesor con vínculo aceptado, DISTRICT_TRAINING_MANAGER o ADULT_RESOURCES_COORDINATOR."
    )]
    [ProducesResponseType(typeof(BookletDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BookletDto>> Get(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await getHandler.HandleAsync(id, cancellationToken));
    }

    [HttpPost("v1/booklets/{id:long}/advisories")]
    [EndpointSummary("Solicita otro asesor para mi cuadernillo")]
    [EndpointDescription(
        "Solo el dirigente del cuadernillo, tras un rechazo o el fin del vínculo. 400 si el asesor no es elegible; "
            + "409 si ya hay una solicitud o un vínculo abierto, o el cuadernillo está cerrado."
    )]
    [ProducesResponseType(typeof(AdvisoryDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdvisoryDto>> RequestAdvisory(
        [FromRoute] long id,
        [FromBody] ChooseAdvisorDto request,
        CancellationToken cancellationToken
    )
    {
        var advisory = await requestAdvisoryHandler.HandleAsync(id, request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, advisory);
    }
}
