namespace DSC.Domain.Entities;

/// <summary>
/// Módulo aprobado antes del sistema que el Responsable de Formación Distrital registra en el historial
/// de un dirigente, respaldado por un certificado.
/// </summary>
public class PriorModuleRecord
{
    public const int NotesMaxLength = 500;

    public long Id { get; set; }
    public long PersonId { get; set; }
    public long TrainingModuleId { get; set; }
    public DateOnly ApprovalDate { get; set; }
    public long CertificateFileId { get; set; }
    public string? Notes { get; set; }
    public long RegisteredByUserId { get; set; }
    public DateTime RegisteredAt { get; set; }

    public ScoutLeader ScoutLeader { get; set; } = null!;
    public TrainingModule TrainingModule { get; set; } = null!;
    public FileAsset CertificateFile { get; set; } = null!;
    public User RegisteredByUser { get; set; } = null!;
}
