namespace DSC.Domain.Exceptions;

/// <summary>404 <c>urn:dsc:review-assignment:not-found</c>.</summary>
public sealed class ReviewAssignmentNotFoundException()
    : KeyNotFoundException("La asignación de revisor no existe.");

/// <summary>409 <c>urn:dsc:review-assignment:already-answered</c>.</summary>
public sealed class ReviewAssignmentAlreadyAnsweredException()
    : InvalidOperationException("Esta asignación ya fue respondida o reemplazada.");

/// <summary>409 <c>urn:dsc:review-assignment:not-accepted</c>.</summary>
public sealed class ReviewAssignmentNotAcceptedException()
    : InvalidOperationException("Acepta la asignación antes de revisar el envío.");
