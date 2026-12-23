using System.Text.Json.Serialization;
using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

/// <param name="ExpectedAssignmentId">Asignación vigente que se vio; null si no había. Omitirlo es un error.</param>
public sealed record AssignReviewerRequest(
    long ReviewerPersonId,
    string Reason,
    [property: JsonRequired] long? ExpectedAssignmentId
)
{
    public AssignReviewerDto ToDto() => new(ReviewerPersonId, Reason, ExpectedAssignmentId);
}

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
        AssignReviewerRequest request,
        [FromServices] AssignReviewerCommandHandler handler,
        CancellationToken ct
    ) => Ok(await handler.HandleAsync(id, request.ToDto(), ct));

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
