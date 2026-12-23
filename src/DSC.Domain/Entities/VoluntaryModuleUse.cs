namespace DSC.Domain.Entities;

/// <summary>
/// Módulo voluntario usado en la aprobación de un nivel. Deja de contar si ese nivel otorgado se retira.
/// </summary>
public class VoluntaryModuleUse
{
    public long Id { get; private set; }
    public long PersonId { get; private set; }
    public long TrainingModuleId { get; private set; }
    public long GrantedLevelId { get; private set; }

    public ScoutLeaderTrainingLevel GrantedLevel { get; private set; } = null!;

    private VoluntaryModuleUse() { }

    /// <param name="grantedLevel">Nivel del dirigente; puede estar aún sin guardar.</param>
    public static VoluntaryModuleUse Record(
        ScoutLeaderTrainingLevel grantedLevel,
        long trainingModuleId
    ) =>
        new()
        {
            PersonId = grantedLevel.PersonId,
            TrainingModuleId = trainingModuleId,
            GrantedLevel = grantedLevel,
        };
}
