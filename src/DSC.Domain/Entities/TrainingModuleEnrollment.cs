namespace DSC.Domain.Entities;

/// <summary>
/// Inscripción de una persona a una programación. La asistencia se anota por sesión en <see cref="AttendanceList"/>.
/// </summary>
public class TrainingModuleEnrollment
{
    public long Id { get; set; }
    public long TrainingModuleSessionId { get; set; }
    public long PersonId { get; set; }
    public short EnrollmentSourceId { get; set; }

    /// <summary>Condición de la persona al inscribirse; null si se desconocía. No cambia si después se promueve.</summary>
    public string? FormationCondition { get; set; }

    /// <summary>Si la persona tenía cuenta al inscribirse; no depende de la cuenta actual.</summary>
    public bool HadAccount { get; init; }
    public long? RegisteredByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navegación
    public TrainingModuleSession Session { get; set; } = null!;
    public Person Person { get; set; } = null!;
    public EnrollmentSource EnrollmentSource { get; set; } = null!;
    public User? RegisteredByUser { get; set; }
    public ICollection<TrainingModuleEvaluation> GivenEvaluations { get; set; } = [];
}
