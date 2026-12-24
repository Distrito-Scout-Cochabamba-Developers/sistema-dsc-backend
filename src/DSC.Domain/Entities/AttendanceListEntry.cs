namespace DSC.Domain.Entities;

/// <summary>Asistencia de un inscrito en la lista de una sesión.</summary>
public class AttendanceListEntry
{
    public long Id { get; set; }
    public long AttendanceListId { get; set; }
    public long TrainingModuleSessionId { get; init; }
    public long TrainingModuleEnrollmentId { get; set; }
    public bool Present { get; set; }

    // Navegación
    public AttendanceList AttendanceList { get; set; } = null!;
    public TrainingModuleEnrollment Enrollment { get; set; } = null!;
}
