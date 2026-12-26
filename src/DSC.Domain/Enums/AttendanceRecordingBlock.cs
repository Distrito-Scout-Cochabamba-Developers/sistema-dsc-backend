namespace DSC.Domain.Enums;

/// <summary>Motivo por el que aún no, o ya no, se anota la lista de asistencia de una sesión.</summary>
public enum AttendanceRecordingBlock
{
    Cancelled = 1,
    NotStarted = 2,

    /// <summary>Terminó la última sesión no cancelada; no rige para los roles de registro.</summary>
    Closed = 3,
}
