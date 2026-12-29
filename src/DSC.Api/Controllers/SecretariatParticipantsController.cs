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

public record SecretariatEnrollmentRequest(
    string? Modality,
    string? Ci = null,
    string? Extension = null
);

[ApiController]
[Authorize(Roles = "DISTRICT_SECRETARY")]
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
            if (request?.Modality is not null)
                return BadRequest();
            var rover = false;
            // Carnet de Identidad es opcional para conservar el contrato de #157/#159; si llega, se reverifica bajo bloqueo.
            var enrollment = await enrollmentHandler.ExistingAsync(
                sessionId,
                personId,
                currentUser.Id.Value,
                request?.Ci,
                request?.Extension,
                rover,
                cancellationToken
            );
            return StatusCode(StatusCodes.Status201Created, new { enrollmentId = enrollment.Id });
        }
        catch (RoverHasAccountException)
        {
            return Problem(
                statusCode: 409,
                type: "urn:dsc:enrollment:rover-has-account",
                detail: "La persona ya tiene una cuenta."
            );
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
        catch (EmailInUseException)
        {
            return Problem(
                statusCode: 409,
                type: "urn:dsc:secretariat:email-in-use",
                detail: "El correo ya pertenece a otra cuenta."
            );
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
                detail: "El Carnet de Identidad ya tiene coincidencias. Vuelve a buscar."
            );
        }
        catch (PersonCiConflictException)
        {
            return Problem(
                statusCode: 409,
                type: "urn:dsc:secretariat:identity-changed",
                detail: "El Carnet de Identidad ya tiene coincidencias. Vuelve a buscar."
            );
        }
        // Mensaje fijo: el de la excepción puede reflejar datos personales enviados por el cliente.
        catch (DomainException)
        {
            return Problem(statusCode: 400, detail: "Los datos de la persona no son válidos.");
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

    /// <summary>Promueve al titular de una inscripción como Rover sin cuenta.</summary>
    [HttpPost("{personId:long}/promotion")]
    public Task<IActionResult> Promote(
        long personId,
        [FromBody] NewSecretariatLeader request,
        [FromServices] SecretariatEnrollment handler,
        [FromServices] IAccountInvitationDelivery invitations,
        CancellationToken cancellationToken
    ) => RegisterAsync(personId, request, true, handler, invitations, cancellationToken);

    /// <summary>Alta ordinaria de un dirigente sin inscripción nueva, con identidad verificada.</summary>
    [HttpPost("leaders")]
    public Task<IActionResult> Register(
        [FromQuery] long? personId,
        [FromBody] NewSecretariatLeader request,
        [FromServices] SecretariatEnrollment handler,
        [FromServices] IAccountInvitationDelivery invitations,
        CancellationToken cancellationToken
    ) => RegisterAsync(personId, request, false, handler, invitations, cancellationToken);

    private async Task<IActionResult> RegisterAsync(
        long? personId,
        NewSecretariatLeader request,
        bool promotion,
        SecretariatEnrollment handler,
        IAccountInvitationDelivery invitations,
        CancellationToken cancellationToken
    )
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            var id = await handler.RegisterLeaderAsync(
                personId,
                request,
                promotion,
                cancellationToken
            );
            var invitation = await DeliverAsync(() =>
                invitations.DeliverStandaloneAsync(id, CancellationToken.None)
            );
            return StatusCode(201, new { invitationId = id, invitation });
        }
        catch (LeaderRegistrationConflict ex)
        {
            return Problem(
                statusCode: 409,
                type: $"urn:dsc:secretariat:{ex.Code}",
                detail: ex.Code switch
                {
                    "account-exists" => "La persona ya tiene una cuenta.",
                    "no-rover-participation" =>
                        "No hay participaciones como Rover sin cuenta. Usa el alta normal de dirigente.",
                    _ =>
                        "La persona tiene participaciones como Rover sin cuenta. Usa la promoción.",
                }
            );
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
                detail: "Vuelve a buscar la identidad."
            );
        }
        catch (EmailInUseException)
        {
            return Problem(
                statusCode: 409,
                type: "urn:dsc:secretariat:email-in-use",
                detail: "El correo ya pertenece a otra cuenta."
            );
        }
        catch (DomainException)
        {
            return Problem(statusCode: 400, detail: "Los datos de la persona no son válidos.");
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
