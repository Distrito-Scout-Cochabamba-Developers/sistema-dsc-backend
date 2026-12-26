using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Tags(OpenApiTags.Calendar)]
[Route("v1/calendar")]
public class CalendarController(
    ListCalendarSessionsQueryHandler listHandler,
    EnrollInCalendarSessionCommandHandler enrollHandler,
    CancelCalendarEnrollmentCommandHandler cancelEnrollmentHandler
) : ControllerBase
{
    /// <summary>
    /// Lista programaciones con fecha (bloques de <c>training_module_schedule</c>).
    /// </summary>
    [HttpGet("sessions")]
    [AllowAnonymous]
    [EndpointSummary("Lista programaciones del calendario")]
    [EndpointDescription(
        "Público. from/to opcionales (YYYY-MM-DD) filtran por session_date. Con Bearer, isEnrolled y canCancelEnrollment reflejan a la persona del JWT."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<CalendarSessionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CalendarSessionDto>>> ListSessions(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? name,
        CancellationToken cancellationToken
    )
    {
        if (from > to)
            return BadRequest();
        var sessions = await listHandler.HandleAsync(
            new ListCalendarSessionsQuery(from, to),
            cancellationToken
        );
        return Ok(
            string.IsNullOrWhiteSpace(name)
                ? sessions
                : sessions
                    .Where(s =>
                        s.ModuleName.Contains(name.Trim(), StringComparison.OrdinalIgnoreCase)
                    )
                    .ToArray()
        );
    }

    /// <summary>
    /// Inscribe a la persona del JWT en una programación.
    /// </summary>
    [HttpPost("sessions/{id:long}/enrollments")]
    [Authorize]
    [EndpointSummary("Inscribe al usuario autenticado en una programación")]
    [EndpointDescription(
        "Requiere JWT. Cuerpo vacío. 201 con la sesión actualizada. 409 si ya está inscrito, es disertante de la programación, el cupo se agotó o la inscripción está cerrada."
    )]
    [ProducesResponseType(typeof(CalendarEnrollmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CalendarEnrollmentDto>> Enroll(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        var result = await enrollHandler.HandleAsync(
            new EnrollInCalendarSessionCommand(id),
            cancellationToken
        );
        return Created($"/api/v1/calendar/sessions/{id}/enrollments/{result.EnrollmentId}", result);
    }

    /// <summary>
    /// Cancela la inscripción de la persona del JWT en una programación.
    /// </summary>
    [HttpDelete("sessions/{id:long}/enrollments/me")]
    [Authorize]
    [EndpointSummary("Cancela la inscripción propia en una programación")]
    [EndpointDescription(
        "Requiere JWT. Sin cuerpo. 200 con la programación actualizada y el cupo liberado; permite volver a inscribirse. 404 si no existe o la persona no está inscrita. 409 si ya comenzó su primera sesión no cancelada, tiene asistencia anotada, o está cancelada, cerrada o finalizada. El cierre de inscripciones no impide cancelar."
    )]
    [ProducesResponseType(typeof(CalendarSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CalendarSessionDto>> CancelEnrollment(
        [FromRoute] long id,
        CancellationToken cancellationToken
    ) =>
        Ok(
            await cancelEnrollmentHandler.HandleAsync(
                new CancelCalendarEnrollmentCommand(id),
                cancellationToken
            )
        );
}
