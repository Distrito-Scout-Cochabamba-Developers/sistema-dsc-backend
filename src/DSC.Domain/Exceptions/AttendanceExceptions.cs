namespace DSC.Domain.Exceptions;

/// <summary>400 <c>urn:dsc:attendance:invalid-entries</c>.</summary>
public sealed class InvalidAttendanceEntriesException(string message) : DomainException(message);

/// <summary>400 <c>urn:dsc:attendance:no-changes</c>.</summary>
public sealed class NoAttendanceChangesException()
    : DomainException("Ninguna entrada cambia la asistencia anotada.");

/// <summary>409 <c>urn:dsc:attendance:session-cancelled</c>.</summary>
public sealed class AttendanceSessionCancelledException()
    : InvalidOperationException("La sesión está cancelada: no se anota su lista de asistencia.");

/// <summary>409 <c>urn:dsc:attendance:session-not-started</c>.</summary>
public sealed class AttendanceSessionNotStartedException()
    : InvalidOperationException(
        "La lista de asistencia no se anota antes de la hora de inicio de la sesión."
    );

/// <summary>409 <c>urn:dsc:attendance:recording-closed</c>.</summary>
public sealed class AttendanceRecordingClosedException()
    : InvalidOperationException(
        "El plazo del Disertante terminó con la última sesión de la programación. La Secretaría Distrital o el Coordinador de Adultos en el Escultismo aún pueden anotar la lista."
    );

/// <summary>409 <c>urn:dsc:attendance:already-recorded</c>.</summary>
public sealed class AttendanceAlreadyRecordedException()
    : InvalidOperationException(
        "La lista de asistencia de esta sesión ya fue anotada. Solo la Secretaría Distrital puede corregirla."
    );

/// <summary>409 <c>urn:dsc:attendance:not-recorded</c>.</summary>
public sealed class AttendanceNotRecordedException()
    : InvalidOperationException("La lista de asistencia de esta sesión aún no fue anotada.");
