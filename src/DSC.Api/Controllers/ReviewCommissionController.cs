using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

[ApiController]
[Authorize]
[Tags(OpenApiTags.ReviewCommission)]
[Route("v1")]
public class ReviewCommissionController(
    ListReviewCommissionMembersQueryHandler listMembersHandler,
    ListReviewCommissionCandidatesQueryHandler listCandidatesHandler,
    InviteToReviewCommissionCommandHandler inviteHandler
) : ControllerBase
{
    [HttpGet("review-commission/members")]
    [Authorize(Roles = BookletSupervisionRoles.PolicyRoles)]
    [EndpointSummary("Lista miembros e invitaciones de la Comisión Revisora")]
    [EndpointDescription(
        "Solo roles de supervisión (Responsable de Formación Distrital y Coordinador de Adultos en el Escultismo)."
    )]
    [ProducesResponseType(
        typeof(IReadOnlyList<ReviewCommissionMembershipDto>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ReviewCommissionMembershipDto>>> ListMembers(
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await listMembersHandler.HandleAsync(cancellationToken));
    }

    [HttpGet("review-commission/candidates")]
    [Authorize(Roles = BookletSupervisionRoles.DistrictTrainingManager)]
    [EndpointSummary("Lista dirigentes elegibles para invitar a la Comisión Revisora")]
    [EndpointDescription(
        "Solo Responsable de Formación Distrital. Dirigentes con IM III y Asesor Personal de Formación vigentes sin membresía ni invitación vigente."
    )]
    [ProducesResponseType(
        typeof(IReadOnlyList<ReviewCommissionCandidateDto>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ReviewCommissionCandidateDto>>> ListCandidates(
        [FromQuery] string? search,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await listCandidatesHandler.HandleAsync(search, cancellationToken));
    }

    [HttpPost("review-commission/invitations")]
    [Authorize(Roles = BookletSupervisionRoles.DistrictTrainingManager)]
    [EndpointSummary("Invita un dirigente elegible a la Comisión Revisora")]
    [EndpointDescription(
        "Solo Responsable de Formación Distrital. Notifica al dirigente y registra una invitación pendiente con plazo configurable (7 días por defecto)."
    )]
    [ProducesResponseType(typeof(ReviewCommissionMembershipDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReviewCommissionMembershipDto>> Invite(
        [FromBody] InviteToReviewCommissionDto request,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        var created = await inviteHandler.HandleAsync(request, cancellationToken);
        return Created("/api/v1/review-commission/members", created);
    }
}
