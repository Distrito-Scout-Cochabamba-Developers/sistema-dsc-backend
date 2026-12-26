using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.AttendanceLists)]
[Route("v1")]
public class AttendanceListsController(
    ListAttendanceSessionsQueryHandler listSessionsHandler,
    GetAttendanceListQueryHandler getHandler,
    RecordAttendanceListCommandHandler recordHandler,
    GetAttendanceCorrectionsQueryHandler correctionsHandler,
    CorrectAttendanceListCommandHandler correctHandler
) : ControllerBase
{
    [HttpPost("sessions/{scheduleId:long}/attendance-list/corrections")]
    [ProducesResponseType(typeof(AttendanceListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AttendanceListDto>> Correct(
        long scheduleId,
        [FromBody] CorrectAttendanceListDto? request,
        CancellationToken cancellationToken
    ) => Ok(await correctHandler.HandleAsync(scheduleId, request, cancellationToken));

    [HttpGet("sessions/{scheduleId:long}/attendance-list/corrections")]
    [ProducesResponseType(typeof(IReadOnlyList<AttendanceCorrectionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<AttendanceCorrectionDto>>> Corrections(
        long scheduleId,
        CancellationToken cancellationToken
    ) => Ok(await correctionsHandler.HandleAsync(scheduleId, cancellationToken));

    [HttpGet("attendance-lists/sessions")]
    [EndpointSummary("Lista las sesiones cuya asistencia puede anotar el usuario")]
    [EndpointDescription(
        "scope=mine (por defecto): sesiones donde el usuario es Disertante. scope=all: todas, solo DISTRICT_SECRETARY o ADULT_RESOURCES_COORDINATOR (403 al resto). from/to filtran por fecha de sesión."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<AttendanceSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AttendanceSessionDto>>> ListSessions(
        [FromQuery] string? scope,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken
    ) => Ok(await listSessionsHandler.HandleAsync(scope, from, to, cancellationToken));

    [HttpGet("sessions/{scheduleId:long}/attendance-list")]
    [EndpointSummary("Obtiene la lista de asistencia de una sesión")]
    [EndpointDescription(
        "Inscritos de la programación (dirigentes y Rover sin cuenta) con la asistencia anotada, si existe. DISTRICT_SECRETARY, ADULT_RESOURCES_COORDINATOR o el Disertante de la sesión."
    )]
    [ProducesResponseType(typeof(AttendanceListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AttendanceListDto>> Get(
        [FromRoute] long scheduleId,
        CancellationToken cancellationToken
    ) => Ok(await getHandler.HandleAsync(scheduleId, cancellationToken));

    [HttpPost("sessions/{scheduleId:long}/attendance-list")]
    [EndpointSummary("Anota la lista de asistencia de una sesión")]
    [EndpointDescription(
        "Una sola vez, con todas las inscripciones de la programación. No se anota una sesión cancelada ni antes de su hora de inicio (Bolivia). El Disertante puede hasta que termina la última sesión no cancelada de la programación; DISTRICT_SECRETARY y ADULT_RESOURCES_COORDINATOR, sin límite. Registra quién la anotó y cuándo."
    )]
    [ProducesResponseType(typeof(AttendanceListDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AttendanceListDto>> Record(
        [FromRoute] long scheduleId,
        [FromBody] RecordAttendanceListDto? request,
        CancellationToken cancellationToken
    )
    {
        var recorded = await recordHandler.HandleAsync(scheduleId, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { scheduleId }, recorded);
    }
}
