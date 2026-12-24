using System.Text.Json.Serialization;
using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace DSC.Api.Controllers;

/// <param name="Capacity">Cupo nuevo; null quita el límite. Omitirlo es un error.</param>
public sealed record ExpandSessionCapacityRequest([property: JsonRequired] int? Capacity);

[ApiController]
[Authorize(Roles = SessionAdminRoles.PolicyRoles)]
[Tags(OpenApiTags.Modules)]
[Route("v1/admin")]
public class AdminCatalogController(
    ListTrainingModulesQueryHandler listModulesHandler,
    GetTrainingModuleByIdQueryHandler getModuleHandler,
    ListTrainingLinesQueryHandler listTrainingLinesHandler,
    ListFacilitiesQueryHandler listFacilitiesHandler,
    CreateTrainingModuleCommandHandler createHandler,
    UpdateTrainingModuleCommandHandler updateHandler,
    DeleteTrainingModuleCommandHandler deleteHandler,
    CreateTrainingModuleSessionCommandHandler createSessionHandler,
    ListAdminModuleSessionsQueryHandler listAdminSessionsHandler,
    UpdateTrainingModuleSessionCommandHandler updateSessionHandler,
    CancelTrainingModuleSessionCommandHandler cancelSessionHandler,
    SearchInternalInstructorsQueryHandler searchInstructorsHandler
) : ControllerBase
{
    /// <summary>
    /// Lista el catálogo de módulos curricular para administración y programación.
    /// </summary>
    [HttpGet("modules")]
    [EndpointSummary("Lista módulos de formación (admin / secretaría / CAE)")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN, DISTRICT_SECRETARY o ADULT_RESOURCES_COORDINATOR. Devuelve training_module ordenado por nombre, con sus líneas de formación. Permite filtro por búsqueda en el nombre."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<TrainingModuleDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<TrainingModuleDto>>> ListModules(
        [FromQuery] string? search,
        CancellationToken cancellationToken
    )
    {
        var modules = await listModulesHandler.HandleAsync(
            new ListTrainingModulesQuery(search),
            cancellationToken
        );
        return Ok(modules);
    }

    /// <summary>
    /// Obtiene un módulo por id.
    /// </summary>
    [HttpGet("modules/{id:long}")]
    [EndpointSummary("Obtiene un módulo por id (admin / secretaría)")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN o DISTRICT_SECRETARY. El id identifica el registro en training_module."
    )]
    [ProducesResponseType(typeof(TrainingModuleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TrainingModuleDto>> GetModuleById(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        var module = await getModuleHandler.HandleAsync(
            new GetTrainingModuleByIdQuery(id),
            cancellationToken
        );
        if (module is null)
            throw new KeyNotFoundException(
                $"No se encontró ningún módulo de capacitación con el id '{id}'."
            );

        return Ok(module);
    }

    /// <summary>
    /// Crea un módulo de formación.
    /// </summary>
    [HttpPost("modules")]
    [Authorize(Roles = CatalogAdminRoles.PolicyRoles)]
    [EndpointSummary("Crea un módulo de formación")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN o DISTRICT_SECRETARY. El nombre debe ser único (máx. 150, case-insensitive). trainingLineCodes debe contener al menos un código existente en training_line, sin duplicados (p. ej. AE, PJ)."
    )]
    [ProducesResponseType(typeof(TrainingModuleDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TrainingModuleDto>> CreateModule(
        [FromBody] WriteTrainingModuleDto body,
        CancellationToken cancellationToken
    )
    {
        var created = await createHandler.HandleAsync(body, cancellationToken);
        return CreatedAtAction(nameof(GetModuleById), new { id = created.Id }, created);
    }

    /// <summary>
    /// Actualiza nombre, descripción y líneas. El id de la ruta no cambia.
    /// </summary>
    [HttpPut("modules/{id:long}")]
    [Authorize(Roles = CatalogAdminRoles.PolicyRoles)]
    [EndpointSummary("Actualiza un módulo de formación")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN o DISTRICT_SECRETARY. El id de la URL identifica el módulo y no se modifica. El body usa name, description y trainingLineCodes; reemplaza las líneas actuales por al menos una línea existente, sin duplicados. unreachableLevels advierte los niveles que perdieron este obligatorio elegible y ya no alcanzan su mínimo; el cambio se guarda igual."
    )]
    [ProducesResponseType(typeof(UpdatedTrainingModuleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<UpdatedTrainingModuleDto>> UpdateModule(
        [FromRoute] long id,
        [FromBody] WriteTrainingModuleDto body,
        CancellationToken cancellationToken
    )
    {
        var updated = await updateHandler.HandleAsync(
            new UpdateTrainingModuleCommand(id, body),
            cancellationToken
        );
        return Ok(updated);
    }

    /// <summary>
    /// Elimina un módulo si no tiene requisitos de nivel, asistencia, sesiones ni plantillas.
    /// </summary>
    [HttpDelete("modules/{id:long}")]
    [Authorize(Roles = CatalogAdminRoles.PolicyRoles)]
    [EndpointSummary("Elimina un módulo de formación")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN o DISTRICT_SECRETARY. 204 si se elimina. 409 si el módulo tiene requisitos de nivel, asistencia, sesiones o plantillas asociadas (FK Restrict)."
    )]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> DeleteModule(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        await deleteHandler.HandleAsync(new DeleteTrainingModuleCommand(id), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Lista líneas de formación para el formulario de alta/edición.
    /// </summary>
    /// <summary>
    /// Busca dirigentes con cuenta activa para asignarlos como disertante interno.
    /// </summary>
    [HttpGet("instructors/candidates")]
    [EndpointSummary("Busca candidatos a disertante interno (dirigentes con cuenta activa)")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN, DISTRICT_SECRETARY o ADULT_RESOURCES_COORDINATOR. Busca personas con cuenta activa por nombre, apellidos, Carnet de Identidad o usuario/correo sin exponer datos sensibles."
    )]
    [ProducesResponseType(
        typeof(IReadOnlyList<InternalInstructorCandidateDto>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<
        ActionResult<IReadOnlyList<InternalInstructorCandidateDto>>
    > SearchInstructorCandidates(
        [FromQuery] string? search,
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default
    )
    {
        var candidates = await searchInstructorsHandler.HandleAsync(
            new SearchInternalInstructorsQuery(search, limit),
            cancellationToken
        );
        return Ok(candidates);
    }

    /// <summary>
    /// Lista todas las programaciones para gestión administrativa (opcionalmente filtradas por módulo).
    /// </summary>
    [HttpGet("sessions")]
    [EndpointSummary("Lista programaciones de módulos (admin / secretaría / CAE)")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN, DISTRICT_SECRETARY o ADULT_RESOURCES_COORDINATOR. Devuelve programaciones con sus bloques horarios, disertante, cupo/inscritos e indicador de editabilidad."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<AdminModuleSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AdminModuleSessionDto>>> ListSessions(
        [FromQuery] long? moduleId,
        CancellationToken cancellationToken
    )
    {
        var sessions = await listAdminSessionsHandler.HandleAsync(
            new ListAdminModuleSessionsQuery(moduleId),
            cancellationToken
        );
        return Ok(sessions);
    }

    /// <summary>
    /// Lista las programaciones de un módulo específico.
    /// </summary>
    [HttpGet("modules/{id:long}/sessions")]
    [EndpointSummary("Lista programaciones de un módulo (admin / secretaría / CAE)")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN, DISTRICT_SECRETARY o ADULT_RESOURCES_COORDINATOR. Devuelve las programaciones del módulo con bloques detallados, lugar, cupo/inscritos, disertante e indicador isEditable."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<AdminModuleSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AdminModuleSessionDto>>> ListModuleSessions(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        var sessions = await listAdminSessionsHandler.HandleAsync(
            new ListAdminModuleSessionsQuery(id),
            cancellationToken
        );
        return Ok(sessions);
    }

    /// <summary>
    /// Crea una programación con bloques de horario para un módulo del catálogo de módulos.
    /// </summary>
    [HttpPost("modules/{id:long}/sessions")]
    [EndpointSummary("Crea una programación de un módulo")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN, DISTRICT_SECRETARY o ADULT_RESOURCES_COORDINATOR. Fecha y horas van en schedules (training_module_schedule). statusCode por defecto PLANNED (Programado). La sede (facilityId) es opcional."
    )]
    [ProducesResponseType(typeof(CalendarSessionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CalendarSessionDto>> CreateModuleSession(
        [FromRoute] long id,
        [FromBody] WriteTrainingModuleSessionDto body,
        CancellationToken cancellationToken
    )
    {
        var created = await createSessionHandler.HandleAsync(
            new CreateTrainingModuleSessionCommand(id, body, CanCurrentUserExpandCapacity()),
            cancellationToken
        );
        return Created($"/api/v1/calendar/sessions/{created.Id}", created);
    }

    /// <summary>
    /// Edita una programación existente antes de la finalización de su última sesión y mientras no esté cerrada ni cancelada.
    /// </summary>
    [HttpPut("sessions/{id:long}")]
    [EndpointSummary("Edita una programación existente (admin / secretaría / CAE)")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN, DISTRICT_SECRETARY o ADULT_RESOURCES_COORDINATOR. Permite modificar fechas/horarios, lugar, disertantes y cupo (>= inscritos o null) hasta antes del fin de la última sesión en -04:00."
    )]
    [ProducesResponseType(typeof(AdminModuleSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdminModuleSessionDto>> UpdateSession(
        [FromRoute] long id,
        [FromBody] WriteTrainingModuleSessionDto body,
        CancellationToken cancellationToken
    )
    {
        var updated = await updateSessionHandler.HandleAsync(
            new UpdateTrainingModuleSessionCommand(id, body, CanCurrentUserExpandCapacity()),
            cancellationToken
        );
        return Ok(updated);
    }

    private bool CanCurrentUserExpandCapacity() =>
        User.IsInRole(CatalogAdminRoles.Admin)
        || User.IsInRole(SessionAdminRoles.AdultResourcesCoordinator);

    /// <summary>
    /// Cancela una programación existente antes de la finalización de su última sesión y registra la transición en historial.
    /// </summary>
    [HttpPost("sessions/{id:long}/cancel")]
    [EndpointSummary("Cancela una programación existente (admin / secretaría / CAE)")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN, DISTRICT_SECRETARY o ADULT_RESOURCES_COORDINATOR. Cambia el estado a CANCELLED, cierra inscripciones y registra la transición en training_module_session_status_history. Rechaza con 409 si ya finalizó, está cerrada, ya fue cancelada o alguna de sus sesiones tiene asistencia anotada."
    )]
    [ProducesResponseType(typeof(AdminModuleSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdminModuleSessionDto>> CancelSession(
        [FromRoute] long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)]
            CancelTrainingModuleSessionDto? body,
        CancellationToken cancellationToken
    )
    {
        var cancelled = await cancelSessionHandler.HandleAsync(
            new CancelTrainingModuleSessionCommand(id, body?.Reason),
            cancellationToken
        );
        return Ok(cancelled);
    }

    /// <summary>
    /// Cancela una sola sesión de la programación; las demás y su asistencia no cambian.
    /// </summary>
    [HttpPost("sessions/{id:long}/schedules/{scheduleId:long}/cancel")]
    [EndpointSummary("Cancela una sesión de una programación (admin / secretaría / CAE)")]
    [EndpointDescription(
        "Guarda quién, cuándo y el motivo opcional, y vuelve a evaluar los módulos con las sesiones no canceladas. Rechaza con 409 si la sesión ya fue cancelada o tiene asistencia anotada, o si la programación finalizó, está cerrada o cancelada."
    )]
    [ProducesResponseType(typeof(AdminModuleSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AdminModuleSessionDto>> CancelSchedule(
        [FromRoute] long id,
        [FromRoute] long scheduleId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)]
            CancelTrainingModuleSessionDto? body,
        [FromServices] CancelScheduleCommandHandler handler,
        CancellationToken cancellationToken
    ) =>
        Ok(
            await handler.HandleAsync(
                new CancelScheduleCommand(id, scheduleId, body?.Reason),
                cancellationToken
            )
        );

    [HttpPut("sessions/{id:long}/capacity")]
    [Authorize(Roles = CatalogAdminRoles.Admin)]
    [EndpointSummary("Amplía el cupo de una programación (solo ADMIN)")]
    [EndpointDescription(
        "capacity es obligatorio: entero no negativo para ampliar o null para quitar el límite."
    )]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ExpandSessionCapacity(
        [FromRoute] long id,
        [FromBody] ExpandSessionCapacityRequest body,
        [FromServices] ExpandTrainingModuleSessionCapacityCommandHandler handler,
        CancellationToken cancellationToken
    )
    {
        await handler.HandleAsync(id, body.Capacity, cancellationToken);
        return NoContent();
    }

    [HttpGet("training-lines")]
    [EndpointSummary("Lista líneas de formación (AE, PJ, GI)")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN o DISTRICT_SECRETARY. Devuelve training_line ordenado por id para el catálogo de módulos admin."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<TrainingLineDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<TrainingLineDto>>> ListTrainingLines(
        CancellationToken cancellationToken
    )
    {
        var lines = await listTrainingLinesHandler.HandleAsync(cancellationToken);
        return Ok(lines);
    }

    /// <summary>
    /// Lista sedes activas disponibles para programar sesiones.
    /// </summary>
    [HttpGet("facilities")]
    [EndpointSummary("Lista sedes activas (admin / secretaría / CAE)")]
    [EndpointDescription(
        "Requiere JWT con rol ADMIN, DISTRICT_SECRETARY o ADULT_RESOURCES_COORDINATOR. Devuelve facility activas ordenadas por nombre."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<FacilityDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<FacilityDto>>> ListFacilities(
        CancellationToken cancellationToken
    )
    {
        var facilities = await listFacilitiesHandler.HandleAsync(cancellationToken);
        return Ok(facilities);
    }
}
