using DSC.Domain.Enums;

namespace DSC.Domain.Entities;

/// <summary>
/// Disertante o formador asignado al dictado de una sesión concreta de módulo.
/// </summary>
public class TrainingModuleInstructor
{
    public long Id { get; set; }
    public long TrainingModuleSessionId { get; set; }
    public long? TrainingModuleScheduleId { get; set; }
    public InstructorType InstructorType { get; set; } = InstructorType.Internal;
    public long? PersonId { get; set; }
    public long? UserId { get; set; }
    public string? ExternalName { get; set; }
    public string? ExternalPhone { get; set; }
    public string? ExternalInstitution { get; set; }
    public DateTime InvitedAt { get; set; } = DateTime.UtcNow;
    public bool IsConfirmed { get; set; }
    public DateTime? ConfirmedAt { get; set; }

    // Navegación
    public TrainingModuleSession Session { get; set; } = null!;
    public TrainingModuleSchedule? Schedule { get; set; }
    public Person? Person { get; set; }
    public User? User { get; set; }
    public ICollection<TrainingModuleEvaluation> Evaluations { get; set; } = [];
}
