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

    /// <summary>
    /// Actualiza el tipo y los datos internos o externos del disertante asignado.
    /// </summary>
    public void ApplyAssignment(
        InstructorType type,
        long? personId,
        long? userId,
        string? externalName,
        string? externalPhone,
        string? externalInstitution
    )
    {
        InstructorType = type;
        PersonId = personId;
        UserId = userId;
        ExternalName = externalName;
        ExternalPhone = externalPhone;
        ExternalInstitution = externalInstitution;
    }
}
