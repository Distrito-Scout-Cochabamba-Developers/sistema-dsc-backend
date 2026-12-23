namespace DSC.Domain.Exceptions;

public sealed class ReviewerNotEligibleException()
    : DomainException("La persona elegida no puede revisar este cuadernillo.");

public sealed class BookletNotReassignableException()
    : InvalidOperationException("El cuadernillo no admite reasignaciones.");

public sealed class ReviewAssignmentChangedException()
    : InvalidOperationException("La asignación cambió. Actualiza el cuadernillo.");

/// <summary>404 <c>urn:dsc:review-assignment:not-found</c>.</summary>
public sealed class ReviewAssignmentNotFoundException()
    : KeyNotFoundException("La asignación de revisor no existe.");

/// <summary>409 <c>urn:dsc:review-assignment:already-answered</c>.</summary>
public sealed class ReviewAssignmentAlreadyAnsweredException()
    : InvalidOperationException("Esta asignación ya fue respondida o reemplazada.");

/// <summary>409 <c>urn:dsc:review-assignment:not-accepted</c>.</summary>
public sealed class ReviewAssignmentNotAcceptedException()
    : InvalidOperationException("Acepta la asignación antes de revisar el envío.");
