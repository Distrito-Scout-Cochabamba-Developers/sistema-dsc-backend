namespace DSC.Domain.Exceptions;

/// <summary>
/// Conflicto al inscribir a una persona. La API lo presenta como 409 sin
/// distinguir el canal que lo originó.
/// </summary>
public class EnrollmentConflictException : InvalidOperationException
{
    public EnrollmentConflictException(string message)
        : base(message) { }
}

/// <summary>La persona ya tiene una inscripción en la programación; no consume otra plaza.</summary>
public sealed class AlreadyEnrolledException : EnrollmentConflictException
{
    public AlreadyEnrolledException()
        : base("Ya estás inscrito en esta sesión.") { }
}

/// <summary>La persona es disertante de la programación: no puede ser también inscrita.</summary>
public sealed class InstructorCannotEnrollException : EnrollmentConflictException
{
    public InstructorCannotEnrollException()
        : base("Eres disertante de este módulo programado, por lo que no puedes inscribirte.") { }
}

/// <summary>El cupo propio de la programación se agotó.</summary>
public sealed class SessionFullException : EnrollmentConflictException
{
    public SessionFullException()
        : base("El cupo de esta sesión se agotó.") { }
}

/// <summary>La programación no admite inscripciones en este momento.</summary>
public sealed class EnrollmentClosedException : EnrollmentConflictException
{
    public EnrollmentClosedException()
        : base("La inscripción de esta programación está cerrada.") { }
}

/// <summary>La programación fue cancelada.</summary>
public sealed class SessionCancelledException : EnrollmentConflictException
{
    public SessionCancelledException()
        : base("Esta programación está cancelada.") { }
}

/// <summary>La programación ya finalizó.</summary>
public sealed class SessionFinishedException : EnrollmentConflictException
{
    public SessionFinishedException()
        : base("Esta programación ya finalizó.") { }
}

/// <summary>Ya se anotó asistencia de alguna sesión: la lista de inscritos no puede cambiar.</summary>
public sealed class EnrollmentAttendanceRecordedException : EnrollmentConflictException
{
    public EnrollmentAttendanceRecordedException()
        : base("No se permiten inscripciones cuando ya se anotó asistencia en la programación.") { }
}

/// <summary>La primera sesión no cancelada ya comenzó: la inscripción no puede cancelarse.</summary>
public sealed class EnrollmentCancellationAfterStartException : EnrollmentConflictException
{
    public EnrollmentCancellationAfterStartException()
        : base("No puedes cancelar tu inscripción porque la programación ya comenzó.") { }
}

/// <summary>Ya se anotó asistencia: la inscripción no puede cancelarse.</summary>
public sealed class EnrollmentCancellationAttendanceRecordedException : EnrollmentConflictException
{
    public EnrollmentCancellationAttendanceRecordedException()
        : base(
            "No puedes cancelar tu inscripción porque ya se anotó asistencia en la programación."
        ) { }
}
