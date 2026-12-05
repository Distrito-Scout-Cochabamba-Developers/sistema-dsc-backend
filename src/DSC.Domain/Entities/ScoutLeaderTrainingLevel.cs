using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.ValueObjects;

namespace DSC.Domain.Entities;

/// <summary>
/// Nivel de formación otorgado a un dirigente, con su origen, quién lo otorgó, certificado opcional y,
/// si se retiró, motivo, quién y cuándo. Solo puede haber uno vigente (no retirado) por persona y nivel.
/// </summary>
public class ScoutLeaderTrainingLevel
{
    public long Id { get; set; }
    public long PersonId { get; set; }
    public TrainingLevelId TrainingLevelId { get; set; }
    public TrainingLevelOrigin Origin { get; set; }
    public DateOnly GrantedOn { get; set; }
    public long GrantedByUserId { get; set; }
    public DateTime GrantedAt { get; set; }
    public long? CertificateFileId { get; set; }
    public string? Notes { get; set; }
    public string? WithdrawalReason { get; set; }
    public long? WithdrawnByUserId { get; set; }
    public DateTime? WithdrawnAt { get; set; }

    public bool IsCurrent => WithdrawnAt is null;

    // Navegación
    public ScoutLeader ScoutLeader { get; set; } = null!;
    public TrainingLevel TrainingLevel { get; set; } = null!;
    public User GrantedByUser { get; set; } = null!;
    public FileAsset? CertificateFile { get; set; }
    public User? WithdrawnByUser { get; set; }

    /// <param name="today">Fecha actual en Bolivia.</param>
    /// <param name="personLevels">Niveles otorgados existentes de la misma persona.</param>
    public static ScoutLeaderTrainingLevel Grant(
        long personId,
        TrainingLevelId trainingLevelId,
        TrainingLevelOrigin origin,
        DateOnly grantedOn,
        long grantedByUserId,
        DateTime grantedAtUtc,
        long? certificateFileId,
        string? notes,
        DateOnly today,
        IEnumerable<ScoutLeaderTrainingLevel> personLevels
    )
    {
        if (grantedOn > today)
            throw new InvalidTrainingLevelGrantDateException();
        if (personLevels.Any(l => l.IsCurrent && l.TrainingLevelId == trainingLevelId))
            throw new TrainingLevelAlreadyGrantedException();

        return new ScoutLeaderTrainingLevel
        {
            PersonId = personId,
            TrainingLevelId = trainingLevelId,
            Origin = origin,
            GrantedOn = grantedOn,
            GrantedByUserId = grantedByUserId,
            GrantedAt = grantedAtUtc,
            CertificateFileId = certificateFileId,
            Notes = notes,
        };
    }

    public void Withdraw(string reason, long withdrawnByUserId, DateTime withdrawnAtUtc)
    {
        if (!IsCurrent)
            throw new TrainingLevelAlreadyWithdrawnException();
        if (string.IsNullOrWhiteSpace(reason))
            throw new TrainingLevelWithdrawalReasonRequiredException();

        WithdrawalReason = reason.Trim();
        WithdrawnByUserId = withdrawnByUserId;
        WithdrawnAt = withdrawnAtUtc;
    }
}
