namespace DSC.Domain.Exceptions;

public sealed class LeaderNotFoundException() : KeyNotFoundException("El dirigente no existe.");

public sealed class PriorModuleCertificateRequiredException()
    : DomainException("El registro manual de un módulo previo requiere el certificado.");

public sealed class InvalidPriorModuleCertificateException()
    : DomainException(
        "El certificado no existe, no es un certificado de módulo previo o lo subió otra persona."
    );

public sealed class PriorModuleCertificateAlreadyUsedException()
    : InvalidOperationException("El certificado ya respalda otro registro.");

public sealed class ApprovalDateInFutureException()
    : DomainException("La fecha de aprobación no puede ser futura.");

public sealed class PriorModuleNotFoundException()
    : DomainException("El módulo de formación no existe.");

public sealed class DuplicatePriorModuleException()
    : InvalidOperationException(
        "El dirigente ya tiene registrado ese módulo previo con la misma fecha de aprobación."
    );

public sealed class LeaderSearchTooShortException(int minLength)
    : DomainException($"La búsqueda de dirigentes requiere al menos {minLength} caracteres.");
