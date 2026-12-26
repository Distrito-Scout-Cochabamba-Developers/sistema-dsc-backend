using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.Capabilities)]
[Route("v1/me/capabilities")]
public class CapabilitiesController(GetMyCapabilitiesQueryHandler handler) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Indica si asesoro, reviso cuadernillos o anoto asistencia")]
    [EndpointDescription(
        "Requiere JWT. `canAdvise`: elegible como Asesor Personal de Formación o con alguna asesoría. `canReview`: "
            + "miembro de la Comisión Revisora o con alguna asignación. `canTakeAttendance`: DISTRICT_SECRETARY, "
            + "ADULT_RESOURCES_COORDINATOR o disertante de alguna sesión. Sin registro de dirigente también responde 200."
    )]
    [ProducesResponseType(typeof(MyCapabilitiesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MyCapabilitiesDto>> Get(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.HandleAsync(cancellationToken));
    }
}
