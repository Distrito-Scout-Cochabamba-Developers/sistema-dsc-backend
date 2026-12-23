using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.DistrictTrainingManager)]
[Tags(OpenApiTags.Booklets)]
[Route("v1/booklets/{id:long}")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
public class BookletManagementController : ControllerBase
{
    [HttpGet("reviewer-candidates")]
    [EndpointSummary("Lista miembros elegibles para reasignar la revisión")]
    public async Task<ActionResult<IReadOnlyList<ReviewerCandidateDto>>> Candidates(
        long id,
        [FromServices] ListReviewerCandidatesQueryHandler handler,
        CancellationToken ct
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.HandleAsync(id, ct));
    }

    [HttpPost("reviewer")]
    [EndpointSummary("Asigna un revisor manualmente")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BookletDto>> Assign(
        long id,
        AssignReviewerDto request,
        [FromServices] AssignReviewerCommandHandler handler,
        CancellationToken ct
    ) => Ok(await handler.HandleAsync(id, request, ct));

    [HttpPost("not-approved")]
    [EndpointSummary("Cierra el cuadernillo como no aprobado")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BookletDto>> Close(
        long id,
        MarkNotApprovedDto request,
        [FromServices] MarkBookletNotApprovedCommandHandler handler,
        CancellationToken ct
    ) => Ok(await handler.HandleAsync(id, request, ct));
}
