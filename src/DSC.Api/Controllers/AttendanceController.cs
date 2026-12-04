using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Tags(OpenApiTags.Attendance)]
[Route("attendance")]
public class AttendanceController(
    LookupLeaderByCiQueryHandler lookupHandler,
    ListTrainingModulesQueryHandler listModulesHandler,
    GetTrainingModuleByIdQueryHandler getModuleHandler,
    RegisterDigitalAttendanceCommandHandler registerHandler
) : ControllerBase
{
    /// <summary>
    /// Lista el catálogo de módulos de módulos de formación para la pantalla de inscripción.
    /// </summary>
    [HttpGet("modules")]
    [EndpointSummary("Lista módulos de formación (asistencia, anónimo)")]
    [EndpointDescription(
        "Público. Devuelve training_module ordenado por nombre, con sus líneas. El CRUD admin vive en /api/v1/admin/modules."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<TrainingModuleDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListModules(CancellationToken cancellationToken)
    {
        var modules = await listModulesHandler.HandleAsync(cancellationToken);
        return Ok(modules);
    }

    /// <summary>
    /// Obtiene un módulo por id (el identificador para el deep link / QR de asistencia).
    /// </summary>
    [HttpGet("modules/{id:long}")]
    [EndpointSummary("Obtiene un módulo por id (asistencia, anónimo)")]
    [EndpointDescription(
        "Público. El id coincide con el identificador del módulo para el deep link / QR de asistencia."
    )]
    [ProducesResponseType(typeof(TrainingModuleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetModuleById(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        var module = await getModuleHandler.HandleAsync(
            new GetTrainingModuleByIdQuery(id),
            cancellationToken
        );
        if (module is null)
            return NotFound(
                new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Módulo No Encontrado",
                    Detail = $"No se encontró ningún módulo de capacitación con el id '{id}'.",
                }
            );

        return Ok(module);
    }

    /// <summary>
    /// Busca un dirigente scout por número de Carnet de Identidad para autocompletar el formulario de asistencia.
    /// </summary>
    [HttpGet("lookup-ci/{ci}")]
    [EndpointSummary("Busca un dirigente por Carnet de Identidad (asistencia, anónimo)")]
    [EndpointDescription(
        "Público. Autocompleta el formulario de asistencia a un módulo. Query opcional: extension."
    )]
    [ProducesResponseType(typeof(ScoutLeaderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> LookupByCi(
        [FromRoute] string ci,
        [FromQuery] string extension = "",
        CancellationToken cancellationToken = default
    )
    {
        var result = await lookupHandler.HandleAsync(
            new LookupLeaderByCiQuery(ci, extension),
            cancellationToken
        );

        if (result == null)
            return NotFound(
                new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Dirigente No Encontrado",
                    Detail =
                        $"No se encontró ningún dirigente registrado con el Carnet de Identidad '{ci}'.",
                }
            );

        return Ok(result);
    }

    /// <summary>
    /// Registra la asistencia digital de un dirigente scout a una sesión de módulo mediante QR.
    /// </summary>
    [HttpPost("register")]
    [EndpointSummary("Registra asistencia digital a un módulo (anónimo)")]
    [EndpointDescription(
        "Público. sessionToken es el código del módulo. Rechaza duplicados (409) y módulos inexistentes (404)."
    )]
    [ProducesResponseType(typeof(ModuleAttendanceResultDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RegisterAttendance(
        [FromBody] RegisterDigitalAttendanceDto request,
        CancellationToken cancellationToken = default
    )
    {
        var result = await registerHandler.HandleAsync(request, cancellationToken);
        return CreatedAtAction(nameof(LookupByCi), new { ci = request.CiNumber }, result);
    }
}
