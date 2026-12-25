using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

/// <summary>Lugares donde se realizan las sesiones presenciales.</summary>
[ApiController]
[Authorize(Roles = SessionAdminRoles.PolicyRoles)]
[Tags(OpenApiTags.Modules)]
[Route("v1/admin/facilities")]
public class FacilitiesController(
    ListFacilitiesQueryHandler listHandler,
    CreateFacilityCommandHandler createHandler,
    UpdateFacilityCommandHandler updateHandler,
    DeleteFacilityCommandHandler deleteHandler
) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Lista lugares (admin / secretaría / CAE)")]
    [EndpointDescription(
        "Ordenados por nombre. Por defecto solo los activos; includeInactive=true incluye los desactivados. isUsed indica que solo puede desactivarse."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<FacilityDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<FacilityDto>>> List(
        [FromQuery] bool includeInactive = false,
        CancellationToken cancellationToken = default
    ) => Ok(await listHandler.HandleAsync(includeInactive, cancellationToken));

    [HttpPost]
    [EndpointSummary("Registra un lugar")]
    [EndpointDescription(
        "El nombre es único sin distinguir mayúsculas ni tildes, también entre los desactivados (409). capacity es opcional; si se indica, limita el cupo de las programaciones."
    )]
    [ProducesResponseType(typeof(FacilityDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<FacilityDto>> Create(
        [FromBody] WriteFacilityDto body,
        CancellationToken cancellationToken
    )
    {
        var created = await createHandler.HandleAsync(body, cancellationToken);
        return Created($"/api/v1/admin/facilities/{created.Id}", created);
    }

    [HttpPut("{id:long}")]
    [EndpointSummary("Edita, desactiva o reactiva un lugar")]
    [EndpointDescription(
        "Las programaciones existentes no cambian. exceedingSessions advierte las vigentes cuyo cupo supera la nueva capacidad."
    )]
    [ProducesResponseType(typeof(UpdatedFacilityDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<UpdatedFacilityDto>> Update(
        [FromRoute] long id,
        [FromBody] WriteFacilityDto body,
        CancellationToken cancellationToken
    ) =>
        Ok(await updateHandler.HandleAsync(new UpdateFacilityCommand(id, body), cancellationToken));

    [HttpDelete("{id:long}")]
    [EndpointSummary("Elimina un lugar que nunca se usó")]
    [EndpointDescription(
        "409 si alguna sesión o grupo scout lo tiene asignado: hay que desactivarlo."
    )]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Delete(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        await deleteHandler.HandleAsync(new DeleteFacilityCommand(id), cancellationToken);
        return NoContent();
    }
}
