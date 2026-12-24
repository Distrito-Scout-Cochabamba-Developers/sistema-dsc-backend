using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.Modules)]
[Route("v1/training-modules")]
public class TrainingModulesController(ListTrainingModulesQueryHandler listHandler) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Lista el catálogo de módulos de formación")]
    [EndpointDescription(
        "Requiere JWT. Ordenado por nombre, con las líneas de cada módulo. La administración vive en /api/v1/admin/modules."
    )]
    [ProducesResponseType(typeof(IReadOnlyList<TrainingModuleDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<TrainingModuleDto>>> List(
        CancellationToken cancellationToken
    ) => Ok(await listHandler.HandleAsync(cancellationToken));
}
