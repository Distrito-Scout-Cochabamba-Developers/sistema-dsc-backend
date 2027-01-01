using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Controllers;

public record SecretariatParticipantLookupRequest(
    string Ci,
    string? Extension,
    long? SessionId = null
);

public record SecretariatEnrollmentRequest(string? Ci = null, string? Extension = null);

[ApiController]
[Authorize(Roles = SystemRoles.DistrictSecretary)]
[Route("v1/secretariat/participants")]
public class SecretariatParticipantsController(
    LookupSecretariatParticipantByCiQueryHandler handler,
    ILogger<SecretariatParticipantsController> logger
) : ControllerBase
{
    /// <summary>Confirma la inscripción asistida de un dirigente existente.</summary>
    [HttpPost("{personId:long}/sessions/{sessionId:long}/enrollments")]
    public async Task<IActionResult> Enroll(
        long personId,
        long sessionId,
        [FromBody(
            EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow
        )]
            SecretariatEnrollmentRequest? request,
        [FromServices] SecretariatEnrollment enrollmentHandler,
        [FromServices] ICurrentUser currentUser,
        CancellationToken cancellationToken
    )
    {
        try
        {
            if (currentUser.Id is null)
                return Unauthorized();
            // Carnet de Identidad es opcional para conservar el contrato de #157/#159; si llega, se reverifica bajo bloqueo.
            var enrollment = await enrollmentHandler.ExistingAsync(
                sessionId,
                personId,
                currentUser.Id.Value,
                request?.Ci,
                request?.Extension,
                cancellationToken
            );
            return StatusCode(StatusCodes.Status201Created, new { enrollmentId = enrollment.Id });
        }
        catch (EnrollmentConflictException ex)
        {
            return this.EnrollmentConflictProblem(ex);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (CiExtensionRequiredException)
        {
            return this.ExtensionRequiredProblem();
        }
        catch (AmbiguousSecretariatCiException)
        {
            return Problem(
                statusCode: 409,
                type: "urn:dsc:secretariat:identity-changed",
                detail: "La identidad ya no es inequívoca. Vuelve a buscar."
            );
        }
        catch (DomainException)
        {
            return Problem(
                statusCode: 400,
                detail: "La condición de formación o los datos de identidad no son válidos."
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception ex)
        {
            logger.LogError(
                "Falló la inscripción de Secretaría: {ExceptionType}",
                ex.GetType().Name
            );
            return Problem(statusCode: 500, detail: "No se pudo completar la inscripción.");
        }
    }

    /// <summary>Crea el perfil mínimo y confirma la inscripción de forma atómica.</summary>
    [HttpPost("sessions/{sessionId:long}/enrollments")]
    public async Task<IActionResult> CreateAndEnroll(
        long sessionId,
        [FromBody] NewSecretariatLeader request,
        [FromServices] SecretariatEnrollment enrollmentHandler,
        [FromServices] ICurrentUser currentUser,
        [FromServices] IAccountInvitationDelivery invitations,
        CancellationToken cancellationToken
    )
    {
        try
        {
            if (currentUser.Id is null)
                return Unauthorized();
            var result = await enrollmentHandler.CreateAsync(
                sessionId,
                currentUser.Id.Value,
                request,
                cancellationToken
            );
            // La inscripción ya está confirmada: un fallo de correo nunca la afecta; queda PENDING para reintento manual.
            var invitation = await DeliverAsync(() =>
                invitations.DeliverAsync(result.Id, CancellationToken.None)
            );
            return StatusCode(201, new { enrollmentId = result.Id, invitation });
        }
        catch (Exception ex) when (RegistrationProblem(ex) is { } problem)
        {
            return problem;
        }
        catch (EnrollmentConflictException ex)
        {
            return this.EnrollmentConflictProblem(ex);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception ex)
        {
            logger.LogError(
                "Falló la inscripción de Secretaría: {ExceptionType}",
                ex.GetType().Name
            );
            return Problem(statusCode: 500, detail: "No se pudo completar la inscripción.");
        }
    }

    /// <summary>Consulta si una persona puede promoverse, con sus participaciones como Rover sin cuenta.</summary>
    [HttpPost("promotion-candidate")]
    [EndpointSummary("Consulta un candidato a promoción por Carnet de Identidad (Secretaría)")]
    [EndpointDescription(
        "Requiere el rol DISTRICT_SECRETARY. Devuelve la persona y sus programaciones como Rover sin cuenta con la asistencia por sesión. "
            + "404 participant-not-found si no existe; 409 account-exists si ya tiene cuenta; 409 no-rover-participation si no participó como Rover sin cuenta; "
            + "409 extension-required si hace falta el complemento."
    )]
    [ProducesResponseType(typeof(PromotionCandidateDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PromotionCandidate(
        [FromBody] SecretariatEnrollmentRequest request,
        [FromServices] GetPromotionCandidateQueryHandler candidates,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            var candidate = await candidates.HandleAsync(
                new(request.Ci ?? string.Empty, request.Extension),
                cancellationToken
            );
            return candidate is null
                ? Problem(
                    statusCode: 404,
                    type: "urn:dsc:secretariat:participant-not-found",
                    detail: "No se encontró una persona con el Carnet de Identidad indicado."
                )
                : Ok(candidate);
        }
        catch (Exception ex) when (RegistrationProblem(ex) is { } problem)
        {
            return problem;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception ex)
        {
            logger.LogError("Falló la consulta de promoción: {ExceptionType}", ex.GetType().Name);
            return Problem(statusCode: 500, detail: "No se pudo completar la consulta.");
        }
    }

    /// <summary>Promueve al titular de una inscripción como Rover sin cuenta.</summary>
    [HttpPost("{personId:long}/promotion")]
    public Task<IActionResult> Promote(
        long personId,
        [FromBody] NewSecretariatLeader request,
        [FromServices] SecretariatEnrollment handler,
        [FromServices] IAccountInvitationDelivery invitations,
        CancellationToken cancellationToken
    ) =>
        RegisterAndInviteAsync(
            () => handler.PromoteAsync(personId, request, cancellationToken),
            invitations,
            cancellationToken
        );

    /// <summary>Alta ordinaria de un dirigente sin inscripción nueva, con identidad verificada.</summary>
    [HttpPost("leaders")]
    public Task<IActionResult> Register(
        [FromQuery] long? personId,
        [FromBody] NewSecretariatLeader request,
        [FromServices] SecretariatEnrollment handler,
        [FromServices] IAccountInvitationDelivery invitations,
        CancellationToken cancellationToken
    ) =>
        RegisterAndInviteAsync(
            () => handler.RegisterAsync(personId, request, cancellationToken),
            invitations,
            cancellationToken
        );

    private async Task<IActionResult> RegisterAndInviteAsync(
        Func<Task<long>> register,
        IAccountInvitationDelivery invitations,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            var id = await register();
            var invitation = await DeliverAsync(() =>
                invitations.DeliverStandaloneAsync(id, CancellationToken.None)
            );
            return StatusCode(201, new { invitationId = id, invitation });
        }
        catch (Exception ex) when (RegistrationProblem(ex) is { } problem)
        {
            return problem;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception ex)
        {
            logger.LogError("Falló el alta de dirigente: {ExceptionType}", ex.GetType().Name);
            return Problem(statusCode: 500, detail: "No se pudo completar el alta.");
        }
    }

    /// <summary>Problemas comunes de identidad y elegibilidad; los mensajes son fijos porque la excepción puede reflejar datos personales.</summary>
    private IActionResult? RegistrationProblem(Exception exception) =>
        exception switch
        {
            LeaderRegistrationConflictException conflict => LeaderConflictProblem(conflict.Reason),
            CiExtensionRequiredException => this.ExtensionRequiredProblem(),
            AmbiguousSecretariatCiException or PersonCiConflictException => Problem(
                statusCode: 409,
                type: "urn:dsc:secretariat:identity-changed",
                detail: "El Carnet de Identidad ya tiene coincidencias. Vuelve a buscar."
            ),
            EmailInUseException => Problem(
                statusCode: 409,
                type: "urn:dsc:secretariat:email-in-use",
                detail: "El correo ya pertenece a otra cuenta."
            ),
            DomainException => Problem(
                statusCode: 400,
                detail: "Los datos de la persona no son válidos."
            ),
            _ => null,
        };

    private ObjectResult LeaderConflictProblem(LeaderRegistrationConflictReason reason)
    {
        var (code, detail) = reason switch
        {
            LeaderRegistrationConflictReason.AccountExists => (
                "account-exists",
                "La persona ya tiene una cuenta."
            ),
            LeaderRegistrationConflictReason.NoRoverParticipation => (
                "no-rover-participation",
                "No hay participaciones como Rover sin cuenta. Usa el alta normal de dirigente."
            ),
            LeaderRegistrationConflictReason.PromotionRequired => (
                "promotion-required",
                "La persona tiene participaciones como Rover sin cuenta. Usa la promoción."
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
        };
        return Problem(statusCode: 409, type: $"urn:dsc:secretariat:{code}", detail: detail);
    }

    private async Task<string> DeliverAsync(Func<Task<InvitationDeliveryOutcome>> send)
    {
        try
        {
            return await send() == InvitationDeliveryOutcome.Sent ? "SENT" : "PENDING";
        }
        catch (Exception ex)
        {
            logger.LogError(
                "Falló la entrega de la invitación: {ExceptionType}",
                ex.GetType().Name
            );
            return "PENDING";
        }
    }

    /// <summary>Busca una persona por Carnet de Identidad sin crear una inscripción.</summary>
    [HttpPost("lookup")]
    [EndpointSummary("Busca un participante por Carnet de Identidad (Secretaría)")]
    [EndpointDescription(
        "Requiere el rol DISTRICT_SECRETARY. Si hay varias personas con el mismo Carnet de Identidad, requiere una extensión que identifique una sola. No crea perfiles ni inscripciones."
    )]
    [ProducesResponseType(typeof(SecretariatParticipantDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<SecretariatParticipantDto>> Lookup(
        [FromBody] SecretariatParticipantLookupRequest request,
        [FromServices] ITrainingModuleSessionRepository sessions,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var participant = await handler.HandleAsync(
                new LookupSecretariatParticipantByCiQuery(request.Ci, request.Extension),
                cancellationToken
            );
            if (request.SessionId is <= 0)
                return BadRequest();
            var session = request.SessionId is null
                ? null
                : await sessions.GetByIdForCalendarAsync(
                    request.SessionId.Value,
                    cancellationToken
                );
            if (request.SessionId is not null && session is null)
                return NotFound();
            return participant is null
                ? Problem(
                    statusCode: 404,
                    type: "urn:dsc:secretariat:participant-not-found",
                    detail: "No se encontró una persona con el Carnet de Identidad indicado."
                )
                : Ok(
                    participant with
                    {
                        IsEnrolled = session?.Enrollments.Any(e =>
                            e.PersonId == participant.PersonId
                        ),
                    }
                );
        }
        catch (DomainException ex)
        {
            return Problem(statusCode: 400, detail: ex.Message);
        }
        catch (CiExtensionRequiredException)
        {
            return (ObjectResult)this.ExtensionRequiredProblem();
        }
        catch (AmbiguousSecretariatCiException ex)
        {
            return Problem(statusCode: 409, detail: ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception ex)
        {
            // Exceptions from data access can contain personal data. Log the type only.
            logger.LogError("Falló la consulta de Secretaría: {ExceptionType}", ex.GetType().Name);
            return Problem(statusCode: 500, detail: "No se pudo completar la consulta.");
        }
    }
}
