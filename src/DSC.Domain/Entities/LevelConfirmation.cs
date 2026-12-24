using DSC.Domain.ValueObjects;

namespace DSC.Domain.Entities;

/// <summary>
/// Confirmación de nivel de un cuadernillo: une la versión aprobada de su tercer envío con el nivel otorgado
/// que la respalda, nuevo o ya vigente. Quién y cuándo están en el cierre del cuadernillo.
/// </summary>
public class LevelConfirmation
{
    public long SubmissionId { get; private set; }
    public long BookletId { get; private set; }
    public long PersonId { get; private set; }
    public TrainingLevelId TrainingLevelId { get; private set; }
    public long GrantedLevelId { get; private set; }

    public Submission Submission { get; private set; } = null!;
    public Booklet Booklet { get; private set; } = null!;
    public ScoutLeaderTrainingLevel GrantedLevel { get; private set; } = null!;

    /// <summary>Voluntarios presentados en el envío; puede no haber ninguno.</summary>
    public ICollection<VoluntaryModuleUse> VoluntaryUses { get; private set; } = [];

    private LevelConfirmation() { }

    /// <param name="booklet">Con el tercer envío aprobado y su cotejo cargados.</param>
    /// <param name="grantedLevel">Nivel vigente del dirigente; puede estar aún sin guardar.</param>
    public static LevelConfirmation Record(Booklet booklet, ScoutLeaderTrainingLevel grantedLevel)
    {
        var third = booklet.ApprovedThirdSubmission;
        var check =
            third.ModuleCheck
            ?? throw new InvalidOperationException("El tercer envío no tiene su cotejo cargado.");
        if (
            grantedLevel.PersonId != booklet.LeaderPersonId
            || grantedLevel.TrainingLevelId != booklet.TrainingLevelId
        )
            throw new InvalidOperationException(
                "El nivel otorgado no es del dirigente y nivel del cuadernillo."
            );

        return new LevelConfirmation
        {
            SubmissionId = third.Id,
            Submission = third,
            BookletId = booklet.Id,
            Booklet = booklet,
            PersonId = booklet.LeaderPersonId,
            TrainingLevelId = booklet.TrainingLevelId,
            GrantedLevel = grantedLevel,
            VoluntaryUses =
            [
                .. check
                    .Modules.Where(module => !module.Mandatory)
                    .Select(module => VoluntaryModuleUse.Of(third.Id, module.TrainingModuleId)),
            ],
        };
    }
}

/// <summary>
/// Módulo voluntario usado en una confirmación de nivel. Deja de contar si se retira el nivel otorgado.
/// </summary>
public class VoluntaryModuleUse
{
    public long SubmissionId { get; private set; }
    public long TrainingModuleId { get; private set; }

    public LevelConfirmation Confirmation { get; private set; } = null!;

    private VoluntaryModuleUse() { }

    internal static VoluntaryModuleUse Of(long submissionId, long trainingModuleId) =>
        new() { SubmissionId = submissionId, TrainingModuleId = trainingModuleId };
}
