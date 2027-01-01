using DSC.Application.Authorization;
using DSC.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

/// <summary>
/// Invitaciones de activación de cuentas creadas por la inscripción asistida. El reintento es solo manual.
/// Las respuestas no contienen correo, usuario, enlace ni Carnet de Identidad.
/// </summary>
[ApiController]
[Authorize(Roles = SystemRoles.DistrictSecretary)]
[Route("v1/secretariat/invitations")]
public class SecretariatInvitationsController(
    IAccountInvitationDelivery delivery,
    ILogger<SecretariatInvitationsController> logger
) : ControllerBase
{
    /// <summary>Invitaciones aún no entregadas (sin datos personales).</summary>
    [HttpGet("pending")]
    public async Task<IActionResult> Pending(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await delivery.ListPendingAsync(cancellationToken));
    }

    /// <summary>Reintenta manualmente la entrega. No modifica la inscripción ni crea otra.</summary>
    [HttpPost("{enrollmentId:long}/retry")]
    public Task<IActionResult> Retry(long enrollmentId, CancellationToken cancellationToken) =>
        RetryAsync(() => delivery.DeliverAsync(enrollmentId, cancellationToken), cancellationToken);

    /// <summary>Reintenta el envío de una invitación de alta sin inscripción asociada.</summary>
    [HttpPost("standalone/{invitationId:long}/retry")]
    public Task<IActionResult> RetryStandalone(
        long invitationId,
        CancellationToken cancellationToken
    ) =>
        RetryAsync(
            () => delivery.DeliverStandaloneAsync(invitationId, cancellationToken),
            cancellationToken
        );

    private async Task<IActionResult> RetryAsync(
        Func<Task<InvitationDeliveryOutcome>> send,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            return await send() switch
            {
                InvitationDeliveryOutcome.Sent => Ok(new { invitation = "SENT" }),
                InvitationDeliveryOutcome.Pending => Problem(
                    statusCode: 502,
                    type: "urn:dsc:invitation:delivery-failed",
                    detail: "No se pudo entregar el correo. Sigue pendiente; puedes reintentar."
                ),
                InvitationDeliveryOutcome.AlreadySent => Problem(
                    statusCode: 409,
                    type: "urn:dsc:invitation:already-sent",
                    detail: "La invitación ya fue entregada."
                ),
                InvitationDeliveryOutcome.NotEligible => Problem(
                    statusCode: 409,
                    type: "urn:dsc:invitation:not-eligible",
                    detail: "La cuenta ya no admite una invitación."
                ),
                _ => NotFound(),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception ex)
        {
            logger.LogError("Falló el reintento de invitación: {ExceptionType}", ex.GetType().Name);
            return Problem(statusCode: 500, detail: "No se pudo completar el reintento.");
        }
    }
}
