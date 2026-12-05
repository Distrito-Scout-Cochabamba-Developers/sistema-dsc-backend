using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>
/// Módulo aprobado antes del sistema que el Responsable de Formación Distrital registra en el historial
/// de un dirigente, respaldado por un certificado.
/// </summary>
public class PriorModuleRecord
{
    public const int NotesMaxLength = 500;

    public long Id { get; private set; }
    public long PersonId { get; private set; }
    public long TrainingModuleId { get; private set; }
    public DateOnly ApprovalDate { get; private set; }
    public long CertificateFileId { get; private set; }
    public string? Notes { get; private set; }
    public long RegisteredByUserId { get; private set; }
    public DateTime RegisteredAt { get; private set; }

    public ScoutLeader ScoutLeader { get; set; } = null!;
    public TrainingModule TrainingModule { get; set; } = null!;
    public FileAsset CertificateFile { get; set; } = null!;
    public User RegisteredByUser { get; set; } = null!;

    private PriorModuleRecord() { }

    public static PriorModuleRecord Register(
        long personId,
        long trainingModuleId,
        DateOnly approvalDate,
        long certificateFileId,
        string? notes,
        long registeredByUserId,
        DateTime registeredAtUtc,
        DateOnly today
    )
    {
        var trimmedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (trimmedNotes?.Length > NotesMaxLength)
            throw new RequestValidationException(
                $"Las notas admiten hasta {NotesMaxLength} caracteres."
            );
        if (approvalDate > today)
            throw new ApprovalDateInFutureException();

        return new PriorModuleRecord
        {
            PersonId = personId,
            TrainingModuleId = trainingModuleId,
            ApprovalDate = approvalDate,
            CertificateFileId = certificateFileId,
            Notes = trimmedNotes,
            RegisteredByUserId = registeredByUserId,
            RegisteredAt = registeredAtUtc,
        };
    }
}
