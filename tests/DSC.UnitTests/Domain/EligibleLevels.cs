using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;

namespace DSC.UnitTests.Domain;

/// <summary>Niveles vigentes que exige ser Asesor Personal de Formación o miembro de la Comisión Revisora.</summary>
internal static class EligibleLevels
{
    public static ScoutLeaderTrainingLevel[] Of(long personId) =>
        [
            Granted(TrainingAdvisorEligibility.PersonalTrainingAdvisorLevelCode, personId),
            Granted(TrainingAdvisorEligibility.WoodBadgeIIILevelCode, personId),
        ];

    public static ScoutLeaderTrainingLevel Granted(string code, long personId)
    {
        var level = ScoutLeaderTrainingLevel.Grant(
            personId,
            1,
            TrainingLevelOrigin.ManualRegistration,
            new DateOnly(2025, 1, 1),
            1,
            new DateTime(2025, 1, 1, 12, 0, 0, DateTimeKind.Utc),
            null,
            null,
            new DateOnly(2025, 1, 1),
            []
        );
        level.TrainingLevel = new TrainingLevel(1, code, code, new TrainingLine(1, "PJ", "PJ"));
        return level;
    }
}
