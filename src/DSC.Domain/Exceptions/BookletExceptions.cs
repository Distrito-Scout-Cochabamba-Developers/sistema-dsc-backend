namespace DSC.Domain.Exceptions;

/// <summary>409 <c>urn:dsc:booklet:level-completed</c>.</summary>
public sealed class BookletLevelCompletedException()
    : InvalidOperationException("El dirigente ya completó el nivel IM III.");

/// <summary>409 <c>urn:dsc:booklet:third-submission-required</c>.</summary>
public sealed class BookletThirdSubmissionRequiredException()
    : InvalidOperationException(
        "Para iniciar otro cuadernillo, primero debes realizar el tercer envío de tu cuadernillo IM I-II."
    );

/// <summary>409 <c>urn:dsc:booklet:already-active</c>.</summary>
public sealed class BookletAlreadyActiveException()
    : InvalidOperationException("Ya tienes un cuadernillo activo.");

/// <summary>409 <c>urn:dsc:booklet:closed</c>.</summary>
public sealed class BookletClosedException()
    : InvalidOperationException("El cuadernillo ya está cerrado.");

/// <summary>409 <c>urn:dsc:booklet:invalid-transition</c>.</summary>
public sealed class BookletInvalidTransitionException(string message)
    : InvalidOperationException(message);

/// <summary>409 <c>urn:dsc:level-confirmation:not-pending</c>.</summary>
public sealed class LevelConfirmationNotPendingException()
    : InvalidOperationException(
        "Un cuadernillo del lote ya no está pendiente de confirmación. Actualiza la lista."
    );

/// <summary>404 <c>urn:dsc:booklet:not-found</c>.</summary>
public sealed class BookletNotFoundException() : KeyNotFoundException("El cuadernillo no existe.");

/// <summary>404 <c>urn:dsc:advisory:not-found</c>.</summary>
public sealed class AdvisoryNotFoundException()
    : KeyNotFoundException("El vínculo de asesoría no existe.");

/// <summary>400 <c>urn:dsc:advisory:advisor-not-eligible</c>.</summary>
public sealed class TrainingAdvisorNotEligibleException()
    : DomainException(
        "Solo puedes elegir a dirigentes con IM III y el nivel Asesor Personal de Formación."
    );

/// <summary>400 <c>urn:dsc:advisory:self-not-allowed</c>.</summary>
public sealed class SelfAdvisoryNotAllowedException()
    : DomainException("No puedes seleccionarte a ti mismo como Asesor Personal de Formación.");

/// <summary>400 <c>urn:dsc:advisory:invalid-reason</c>.</summary>
public sealed class InvalidAdvisoryReasonException(int maxLength)
    : DomainException($"El motivo no puede superar los {maxLength} caracteres.");

/// <summary>409 <c>urn:dsc:advisory:open-already-exists</c>.</summary>
public sealed class OpenAdvisoryAlreadyExistsException()
    : InvalidOperationException(
        "El cuadernillo ya tiene una solicitud de asesoría pendiente o un vínculo activo."
    );

/// <summary>409 <c>urn:dsc:advisory:already-responded</c>.</summary>
public sealed class AdvisoryAlreadyRespondedException()
    : InvalidOperationException("La solicitud de asesoría ya fue respondida.");

/// <summary>409 <c>urn:dsc:advisory:cancelled</c>.</summary>
public sealed class AdvisoryCancelledException()
    : InvalidOperationException(
        "La solicitud quedó cancelada: al aceptarla ya no tenías vigentes IM III y el nivel Asesor Personal de Formación."
    );

/// <summary>409 <c>urn:dsc:advisory:not-active</c>.</summary>
public sealed class AdvisoryNotActiveException()
    : InvalidOperationException("Solo se puede terminar un vínculo de asesoría activo.");
