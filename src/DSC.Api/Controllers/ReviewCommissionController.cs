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
    InviteToReviewCommissionCommandHandler inviteHandler,
    ListMyReviewCommissionInvitationsQueryHandler listMyInvitationsHandler,
    AcceptReviewCommissionInvitationCommandHandler acceptHandler,
    RejectReviewCommissionInvitationCommandHandler rejectHandler,
    RemoveReviewCommissionMemberCommandHandler removeHandler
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

    [HttpPost("review-commission/members/{id:long}/remove")]
    [Authorize(Roles = BookletSupervisionRoles.DistrictTrainingManager)]
    [EndpointSummary("Da de baja a un miembro de la Comisión Revisora")]
    [EndpointDescription(
        "Solo Responsable de Formación Distrital, con motivo opcional de hasta 255 caracteres. Sus revisiones en curso se reasignan y se notifica a los nuevos revisores. 404 si no existe, 409 si no es miembro."
    )]
    [ProducesResponseType(typeof(ReviewCommissionMembershipDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReviewCommissionMembershipDto>> Remove(
        [FromRoute] long id,
        [FromBody] RemoveReviewCommissionMemberDto? request,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await removeHandler.HandleAsync(id, request, cancellationToken));
    }

    [HttpGet("me/review-commission/invitations")]
    [EndpointSummary("Lista mis invitaciones pendientes a la Comisión Revisora")]
    [EndpointDescription(
        "Requiere JWT con personId. Solo devuelve invitaciones pendientes vigentes."
    )]
    [ProducesResponseType(
        typeof(IReadOnlyList<ReviewCommissionMembershipDto>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ReviewCommissionMembershipDto>>> ListMyInvitations(
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await listMyInvitationsHandler.HandleAsync(cancellationToken));
    }

    [HttpPost("review-commission/invitations/{id:long}/accept")]
    [EndpointSummary("Acepta una invitación a la Comisión Revisora")]
    [EndpointDescription(
        "Solo el dirigente invitado. 403 si es otra persona, 404 si no existe, 409 si ya se respondió o venció. "
            + "Si ya no tiene vigentes IM III y Asesor Personal de Formación, la invitación pasa a CANCELLED y responde 409."
    )]
    [ProducesResponseType(typeof(ReviewCommissionMembershipDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReviewCommissionMembershipDto>> Accept(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await acceptHandler.HandleAsync(id, cancellationToken));
    }

    [HttpPost("review-commission/invitations/{id:long}/reject")]
    [EndpointSummary("Rechaza una invitación a la Comisión Revisora")]
    [EndpointDescription(
        "Solo el dirigente invitado. 403 si es otra persona, 404 si no existe, 409 si ya se respondió o venció."
    )]
    [ProducesResponseType(typeof(ReviewCommissionMembershipDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReviewCommissionMembershipDto>> Reject(
        [FromRoute] long id,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await rejectHandler.HandleAsync(id, cancellationToken));
    }
}
