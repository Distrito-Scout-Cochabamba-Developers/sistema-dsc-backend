using DSC.Domain.Enums;

namespace DSC.Domain.Exceptions;

/// <summary>400 <c>urn:dsc:submission:missing-file</c>.</summary>
public sealed class MissingSubmissionFileException : DomainException
{
    private MissingSubmissionFileException(string message)
        : base(message) { }

    public static MissingSubmissionFileException For(SubmissionFileKind kind) =>
        new(
            kind == SubmissionFileKind.ProgramCycle
                ? "Falta el ciclo de programa en Excel. Es obligatorio en cada envío."
                : "Falta el cuadernillo en PDF. Es obligatorio en cada envío."
        );
}

/// <summary>409 <c>urn:dsc:submission:out-of-sequence</c>.</summary>
public sealed class SubmissionOutOfSequenceException()
    : InvalidOperationException(
        "Este no es el siguiente envío del cuadernillo. Actualiza la página e inténtalo de nuevo."
    );

/// <summary>409 <c>urn:dsc:submission:leader-without-branch</c>.</summary>
public sealed class LeaderWithoutBranchException()
    : InvalidOperationException(
        "El dirigente no tiene una rama actual en su perfil. Debe registrarla antes del primer envío."
    );

/// <summary>409 <c>urn:dsc:submission:branch-update-pending</c>.</summary>
public sealed class BranchUpdatePendingException()
    : InvalidOperationException(
        "Indicaste que la rama no es correcta. Podrás enviar cuando el dirigente actualice su rama actual."
    );

/// <summary>409 <c>urn:dsc:submission:branch-mismatch</c>.</summary>
public sealed class BranchMismatchException()
    : InvalidOperationException(
        "La rama indicada no es la rama actual del dirigente. Revísala e inténtalo de nuevo."
    );

/// <summary>409 <c>urn:dsc:submission:branch-already-confirmed</c>.</summary>
public sealed class BranchAlreadyConfirmedException()
    : InvalidOperationException("La rama del cuadernillo ya quedó confirmada en el primer envío.");

/// <summary>404 <c>urn:dsc:submission:not-found</c>.</summary>
public sealed class SubmissionNotFoundException() : KeyNotFoundException("El envío no existe.");

/// <summary>409 <c>urn:dsc:submission:already-reviewed</c>.</summary>
public sealed class SubmissionAlreadyReviewedException()
    : InvalidOperationException("La revisión de este envío ya terminó.");

/// <summary>400 <c>urn:dsc:submission:first-cannot-be-approved</c>.</summary>
public sealed class FirstSubmissionCannotBeApprovedException()
    : DomainException("El primer envío siempre termina observado.");

/// <summary>400 <c>urn:dsc:submission:observation-required</c>.</summary>
public sealed class ObservationRequiredException()
    : DomainException("Escribe al menos una observación para marcar el envío como observado.");

/// <summary>400 <c>urn:dsc:submission:invalid-observation</c>.</summary>
public sealed class InvalidObservationException(string message) : DomainException(message);

/// <summary>400 <c>urn:dsc:submission:module-not-presentable</c>.</summary>
public sealed class ModuleNotPresentableException()
    : DomainException(
        "Uno de los módulos elegidos está repetido o ya no es presentable. Actualiza la lista y vuelve a elegir."
    );
