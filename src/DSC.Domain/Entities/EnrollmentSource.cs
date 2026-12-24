namespace DSC.Domain.Entities;

/// <summary>
/// Clasificador del canal u origen de inscripción (AUTHENTICATED_USER, SECRETARIAT).
/// </summary>
public class EnrollmentSource
{
    public short Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    // Colecciones de navegación
    public ICollection<TrainingModuleEnrollment> Enrollments { get; set; } = [];
}
