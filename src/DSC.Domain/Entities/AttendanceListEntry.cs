namespace DSC.Domain.Entities;

/// <summary>Asistencia de un inscrito en la lista de una sesión.</summary>
public class AttendanceListEntry(bool present)
{
    public long Id { get; init; }
    public long AttendanceListId { get; init; }
    public long TrainingModuleSessionId { get; init; }
    public long TrainingModuleEnrollmentId { get; init; }
    public bool Present { get; private set; } = present;

    // Navegación
    public AttendanceList AttendanceList { get; private set; } = null!;
    public TrainingModuleEnrollment Enrollment { get; private set; } = null!;

    internal void Correct(bool present) => Present = present;
}
