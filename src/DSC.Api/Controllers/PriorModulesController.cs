using DSC.Application.Commands;
using DSC.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.TrainingHistory)]
[Route("v1/leaders/{personId:long}/prior-modules")]
public class PriorModulesController(RegisterPriorModuleCommandHandler registerHandler)
    : ControllerBase
{
    [HttpPost]
    [EndpointSummary("Registra un módulo aprobado antes del sistema")]
    [EndpointDescription(
        "Solo Responsable de Formación Distrital. Requiere el id de un archivo `PRIOR_MODULE_CERTIFICATE` subido por quien registra, "
            + "el módulo y la fecha de aprobación (no futura en Bolivia). 400 si falta o no vale el certificado, la fecha es futura o el módulo no existe; "
            + "403 para otros roles; 404 si el dirigente no existe; 409 si el certificado ya se usó o el módulo ya está registrado con esa fecha."
    )]
    [ProducesResponseType(typeof(PriorModuleRecordDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PriorModuleRecordDto>> Register(
        [FromRoute] long personId,
        [FromBody] RegisterPriorModuleDto request,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        var created = await registerHandler.HandleAsync(personId, request, cancellationToken);
        return Created($"/api/v1/leaders/{personId}/training-history", created);
    }
}
