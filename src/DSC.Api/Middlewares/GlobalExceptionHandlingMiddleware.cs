using System.Net;
using DSC.Api.Conventions;
using DSC.Application.Queries;
using DSC.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace DSC.Api.Middlewares;

public class GlobalExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionHandlingMiddleware> logger
)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (InvalidCredentialsException ex)
        {
            logger.LogInformation(
                "Intento de autenticación fallido en {Path}.",
                context.Request.Path
            );
            await HandleExceptionAsync(context, ex);
        }
        catch (RequestValidationException ex)
        {
            logger.LogWarning(
                "Solicitud inválida en {Path}: {Message}",
                context.Request.Path,
                ex.Message
            );
            await HandleExceptionAsync(context, ex);
        }
        catch (ResourceAccessDeniedException ex)
        {
            logger.LogWarning(
                "Acceso a recurso denegado en {Path} (usuario {UserId}).",
                context.Request.Path,
                context.User.FindFirst("sub")?.Value
            );
            await HandleExceptionAsync(context, ex);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            // Límite de cuerpo del servidor (Kestrel): sin esto saldría 500 en lugar de 413.
            logger.LogWarning(
                "Cuerpo de petición demasiado grande en {Path}.",
                context.Request.Path
            );
            await HandleExceptionAsync(context, ex);
        }
        catch (FileTooLargeException ex)
        {
            logger.LogWarning(
                "Archivo demasiado grande en {Path}: límite {MaxFileSizeBytes} bytes.",
                context.Request.Path,
                ex.MaxFileSizeBytes
            );
            await HandleExceptionAsync(context, ex);
        }
        catch (DomainException ex)
        {
            logger.LogWarning(
                "Error de validación de dominio en {Path}: {Message}",
                context.Request.Path,
                ex.Message
            );
            await HandleExceptionAsync(context, ex);
        }
        catch (Exception ex)
        {
            var (statusCode, _, detail) = Describe(ex);
            if (statusCode >= HttpStatusCode.InternalServerError)
                logger.LogError(
                    ex,
                    "Ha ocurrido una excepción no controlada: {Message}",
                    ex.Message
                );
            else
                logger.LogWarning(
                    "Petición rechazada en {Path} con {StatusCode} ({ExceptionType}): {Detail}",
                    context.Request.Path,
                    (int)statusCode,
                    ex.GetType().Name,
                    detail
                );
            await HandleExceptionAsync(context, ex);
        }
    }

    private static (HttpStatusCode StatusCode, string Title, string Detail) Describe(
        Exception exception
    ) =>
        exception switch
        {
            InvalidCredentialsException => (
                HttpStatusCode.Unauthorized,
                "Credenciales Inválidas",
                "Las credenciales son inválidas."
            ),
            // Autorización por recurso: mensaje fijo, sin datos del recurso ni de su dueño.
            ResourceAccessDeniedException => (
                HttpStatusCode.Forbidden,
                "Acceso denegado",
                "No tienes permiso para acceder a este recurso."
            ),

            RequestValidationException validationEx => (
                HttpStatusCode.BadRequest,
                "Solicitud Inválida",
                validationEx.Message
            ),

            UploadTooLargeException uploadEx => (
                HttpStatusCode.RequestEntityTooLarge,
                "Archivo Demasiado Grande",
                uploadEx.Message
            ),

            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => (
                HttpStatusCode.RequestEntityTooLarge,
                "Archivo Demasiado Grande",
                "La petición supera el tamaño máximo permitido."
            ),

            // 413 con Problem Details; hereda de DomainException, por eso va antes.
            FileTooLargeException tooLargeEx => (
                HttpStatusCode.RequestEntityTooLarge,
                "Archivo Demasiado Grande",
                tooLargeEx.Message
            ),

            DomainException domainEx => (
                HttpStatusCode.BadRequest,
                "Error de Validación de Dominio",
                domainEx.Message
            ),

            KeyNotFoundException notFoundEx => (
                HttpStatusCode.NotFound,
                "Recurso No Encontrado",
                notFoundEx.Message
            ),

            // Conflicto de Carnet de Identidad (alta concurrente): mensaje fijo, sin Carnet de Identidad ni datos de la persona.
            PersonCiConflictException => (
                HttpStatusCode.Conflict,
                "Conflicto de Carnet de Identidad",
                "Ya existe una persona con el mismo Carnet de Identidad. Vuelve a buscar."
            ),

            InvalidOperationException conflictEx => (
                HttpStatusCode.Conflict,
                "Conflicto en la Operación",
                conflictEx.Message
            ),

            _ => (
                HttpStatusCode.InternalServerError,
                "Error Interno del Servidor",
                "Ocurrió un error inesperado al procesar la solicitud."
            ),
        };

    private static Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var (statusCode, title, detail) = Describe(exception);
        context.Response.ContentType = "application/problem+json";
        context.Response.StatusCode = (int)statusCode;

        var problemDetails = new ProblemDetails
        {
            Status = (int)statusCode,
            Type = exception switch
            {
                PersonCiConflictException => "urn:dsc:person:ci-conflict",
                ResourceAccessDeniedException => "urn:dsc:authorization:forbidden",
                InvalidBranchRecordDatesException => "urn:dsc:branch-history:invalid-dates",
                CurrentPrimaryBranchExistsException =>
                    "urn:dsc:branch-history:current-primary-exists",
                BranchRecordAlreadyClosedException => "urn:dsc:branch-history:already-closed",
                InvalidAttendanceEntriesException => "urn:dsc:attendance:invalid-entries",
                NoAttendanceChangesException => "urn:dsc:attendance:no-changes",
                AttendanceSessionCancelledException => "urn:dsc:attendance:session-cancelled",
                AttendanceSessionNotStartedException => "urn:dsc:attendance:session-not-started",
                AttendanceRecordingClosedException => "urn:dsc:attendance:recording-closed",
                AttendanceAlreadyRecordedException => "urn:dsc:attendance:already-recorded",
                AttendanceNotRecordedException => "urn:dsc:attendance:not-recorded",
                LeaderNotFoundException => "urn:dsc:training-history:leader-not-found",
                PriorModuleCertificateRequiredException =>
                    "urn:dsc:training-history:certificate-required",
                InvalidPriorModuleCertificateException =>
                    "urn:dsc:training-history:invalid-certificate",
                PriorModuleCertificateAlreadyUsedException =>
                    "urn:dsc:training-history:certificate-already-used",
                ApprovalDateInFutureException => "urn:dsc:training-history:approval-date-in-future",
                PriorModuleNotFoundException => "urn:dsc:training-history:module-not-found",
                DuplicatePriorModuleException => "urn:dsc:training-history:duplicate-prior-module",
                InvalidTrainingLevelGrantDateException =>
                    "urn:dsc:training-level:granted-on-in-future",
                TrainingLevelNotFoundException => "urn:dsc:training-level:level-not-found",
                InvalidTrainingLevelCertificateException =>
                    "urn:dsc:training-level:invalid-certificate",
                TrainingLevelAlreadyGrantedException => "urn:dsc:training-level:already-granted",
                TrainingLevelCertificateAlreadyUsedException =>
                    "urn:dsc:training-level:certificate-already-used",
                LeaderSearchTooShortException => "urn:dsc:training-history:search-too-short",
                TrainingLevelWithdrawalReasonRequiredException =>
                    "urn:dsc:training-level:withdrawal-reason-required",
                TrainingLevelWithdrawalReasonTooLongException =>
                    "urn:dsc:training-level:withdrawal-reason-too-long",
                TrainingLevelGrantNotFoundException => "urn:dsc:training-level:grant-not-found",
                TrainingLevelAlreadyWithdrawnException =>
                    "urn:dsc:training-level:already-withdrawn",
                NotificationNotFoundException => "urn:dsc:notification:not-found",
                InvalidNotificationLimitException => "urn:dsc:notification:invalid-limit",
                BookletLevelCompletedException => "urn:dsc:booklet:level-completed",
                BookletThirdSubmissionRequiredException =>
                    "urn:dsc:booklet:third-submission-required",
                BookletAlreadyActiveException => "urn:dsc:booklet:already-active",
                BookletClosedException => "urn:dsc:booklet:closed",
                BookletInvalidTransitionException => "urn:dsc:booklet:invalid-transition",
                LevelConfirmationNotPendingException => "urn:dsc:level-confirmation:not-pending",
                BookletNotFoundException => "urn:dsc:booklet:not-found",
                AdvisoryNotFoundException => "urn:dsc:advisory:not-found",
                TrainingAdvisorNotEligibleException => "urn:dsc:advisory:advisor-not-eligible",
                SelfAdvisoryNotAllowedException => "urn:dsc:advisory:self-not-allowed",
                InvalidAdvisoryReasonException => "urn:dsc:advisory:invalid-reason",
                OpenAdvisoryAlreadyExistsException => "urn:dsc:advisory:open-already-exists",
                AdvisoryAlreadyRespondedException => "urn:dsc:advisory:already-responded",
                AdvisoryCancelledException => "urn:dsc:advisory:cancelled",
                AdvisoryNotActiveException => "urn:dsc:advisory:not-active",
                MissingSubmissionFileException => "urn:dsc:submission:missing-file",
                SubmissionOutOfSequenceException => "urn:dsc:submission:out-of-sequence",
                ModuleNotPresentableException => "urn:dsc:submission:module-not-presentable",
                SubmissionNotFoundException => "urn:dsc:submission:not-found",
                SubmissionAlreadyReviewedException => "urn:dsc:submission:already-reviewed",
                FirstSubmissionCannotBeApprovedException =>
                    "urn:dsc:submission:first-cannot-be-approved",
                ObservationRequiredException => "urn:dsc:submission:observation-required",
                InvalidObservationException => "urn:dsc:submission:invalid-observation",
                LeaderWithoutBranchException => "urn:dsc:submission:leader-without-branch",
                BranchUpdatePendingException => "urn:dsc:submission:branch-update-pending",
                BranchMismatchException => "urn:dsc:submission:branch-mismatch",
                BranchAlreadyConfirmedException => "urn:dsc:submission:branch-already-confirmed",
                ReviewCommissionInviteeNotEligibleException =>
                    "urn:dsc:review-commission:invitee-not-eligible",
                AlreadyInReviewCommissionException =>
                    "urn:dsc:review-commission:already-in-commission",
                ReviewCommissionInvitationAlreadyAnsweredException =>
                    "urn:dsc:review-commission:invitation-already-answered",
                ReviewCommissionInvitationExpiredException =>
                    "urn:dsc:review-commission:invitation-expired",
                ReviewCommissionInvitationCancelledException =>
                    "urn:dsc:review-commission:invitation-cancelled",
                NotAReviewCommissionMemberException => "urn:dsc:review-commission:not-a-member",
                ReviewCommissionMemberNotFoundException =>
                    "urn:dsc:review-commission:member-not-found",
                ReviewAssignmentNotFoundException => "urn:dsc:review-assignment:not-found",
                ReviewerNotEligibleException => "urn:dsc:review-assignment:reviewer-not-eligible",
                BookletNotReassignableException => "urn:dsc:review-assignment:not-reassignable",
                ReviewAssignmentChangedException => "urn:dsc:review-assignment:changed",
                ReviewAssignmentNotAcceptedException => "urn:dsc:review-assignment:not-accepted",
                ReviewAssignmentAlreadyAnsweredException =>
                    "urn:dsc:review-assignment:already-answered",
                ReviewCommissionInvitationNotFoundException =>
                    "urn:dsc:review-commission:invitation-not-found",
                _ => null,
            },
            Title = title,
            Detail = detail,
            Instance = context.Request.Path,
        };

        return context.Response.WriteAsJsonAsync(problemDetails);
    }
}
