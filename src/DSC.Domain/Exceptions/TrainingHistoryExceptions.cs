namespace DSC.Domain.Exceptions;

/// <summary>404 <c>urn:dsc:training-history:leader-not-found</c>.</summary>
public sealed class LeaderNotFoundException() : KeyNotFoundException("El dirigente no existe.");

/// <summary>400 <c>urn:dsc:training-history:certificate-required</c>.</summary>
public sealed class PriorModuleCertificateRequiredException()
    : DomainException("El registro manual de un módulo previo requiere el certificado.");

/// <summary>400 <c>urn:dsc:training-history:invalid-certificate</c>.</summary>
public sealed class InvalidPriorModuleCertificateException()
    : DomainException(
        "El certificado no existe, no es un certificado de módulo previo o lo subió otra persona."
    );

/// <summary>409 <c>urn:dsc:training-history:certificate-already-used</c>.</summary>
public sealed class PriorModuleCertificateAlreadyUsedException()
    : InvalidOperationException("El certificado ya respalda otro registro.");

/// <summary>400 <c>urn:dsc:training-history:approval-date-in-future</c>.</summary>
public sealed class ApprovalDateInFutureException()
    : DomainException("La fecha de aprobación no puede ser futura.");

/// <summary>400 <c>urn:dsc:training-history:module-not-found</c>.</summary>
public sealed class PriorModuleNotFoundException()
    : DomainException("El módulo de formación no existe.");

/// <summary>409 <c>urn:dsc:training-history:duplicate-prior-module</c>.</summary>
public sealed class DuplicatePriorModuleException()
    : InvalidOperationException(
        "El dirigente ya tiene registrado ese módulo previo con la misma fecha de aprobación."
    );

/// <summary>400 <c>urn:dsc:training-history:search-too-short</c>.</summary>
public sealed class LeaderSearchTooShortException(int minLength)
    : DomainException($"La búsqueda de dirigentes requiere al menos {minLength} caracteres.");
