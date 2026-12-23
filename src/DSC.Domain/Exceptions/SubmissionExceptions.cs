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

/// <summary>409 <c>urn:dsc:submission:third-not-available</c>.</summary>
public sealed class ThirdSubmissionNotAvailableException()
    : InvalidOperationException("El tercer envío todavía no está disponible en el sistema.");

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
        "La rama confirmada no es la rama actual del dirigente. Revísala y confírmala de nuevo."
    );

/// <summary>409 <c>urn:dsc:submission:branch-already-confirmed</c>.</summary>
public sealed class BranchAlreadyConfirmedException()
    : InvalidOperationException("La rama del cuadernillo ya quedó confirmada en el primer envío.");
