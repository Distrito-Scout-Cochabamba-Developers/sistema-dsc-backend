namespace DSC.Domain.Enums;

/// <summary>Motivo por el que una programación no admite inscripciones.</summary>
public enum EnrollmentBlock
{
    Cancelled = 1,
    Finished = 2,
    RegistrationClosed = 3,
    AttendanceRecorded = 4,
    Full = 5,
}
