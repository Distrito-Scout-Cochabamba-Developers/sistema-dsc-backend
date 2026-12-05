using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.BranchHistory)]
[Route("v1")]
public class OrganizationCatalogsController(
    ListScoutGroupsQueryHandler listScoutGroupsHandler,
    ListBranchesQueryHandler listBranchesHandler,
    ListScoutPositionsQueryHandler listScoutPositionsHandler
) : ControllerBase
{
    [HttpGet("scout-groups")]
    [EndpointSummary("Lista los grupos scout")]
    [EndpointDescription("Requiere JWT. Solo grupos activos, ordenados por nombre.")]
    [ProducesResponseType(typeof(IReadOnlyList<ScoutGroupDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ScoutGroupDto>>> ListScoutGroups(
        CancellationToken cancellationToken
    ) => Ok(await listScoutGroupsHandler.HandleAsync(cancellationToken));

    [HttpGet("branches")]
    [EndpointSummary("Lista las ramas")]
    [EndpointDescription(
        "Requiere JWT. Código estable y nombre, de Lobatos a Rovers: CUBS, SCOUTS, VENTURERS, ROVERS."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<BranchDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<BranchDto>>> ListBranches(
        CancellationToken cancellationToken
    ) => Ok(await listBranchesHandler.HandleAsync(cancellationToken));

    [HttpGet("scout-positions")]
    [EndpointSummary("Lista los cargos")]
    [EndpointDescription(
        "Requiere JWT. Id, nombre y aclaración obligatoria del cargo, en el orden del catálogo."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<ScoutPositionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ScoutPositionDto>>> ListScoutPositions(
        CancellationToken cancellationToken
    ) => Ok(await listScoutPositionsHandler.HandleAsync(cancellationToken));
}
