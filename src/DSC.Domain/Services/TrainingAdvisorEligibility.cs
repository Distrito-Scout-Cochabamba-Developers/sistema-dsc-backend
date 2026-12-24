using DSC.Domain.Entities;

namespace DSC.Domain.Services;

/// <summary>
/// Elegible como Asesor Personal de Formación o miembro de la Comisión Revisora: tiene vigentes el
/// nivel Asesor Personal de Formación y el nivel IM III. Los niveles retirados no cuentan.
/// </summary>
public static class TrainingAdvisorEligibility
{
    public const string PersonalTrainingAdvisorLevelCode = "ASESOR_PERSONAL_FORMACION";
    public const string WoodBadgeIIILevelCode = "IM III";

    /// <summary>Motivo con el que se cierra lo que la persona intentó aceptar sin los niveles.</summary>
    public const string CancellationReason =
        "Se canceló automáticamente: al aceptar, ya no tenía vigentes IM III y el nivel Asesor Personal de Formación.";

    public static readonly IReadOnlyList<string> RequiredLevelCodes =
    [
        PersonalTrainingAdvisorLevelCode,
        WoodBadgeIIILevelCode,
    ];

    public static bool IsEligible(IEnumerable<ScoutLeaderTrainingLevel> levels) =>
        MissingLevelCodes(levels).Count == 0;

    public static IReadOnlyList<string> MissingLevelCodes(
        IEnumerable<ScoutLeaderTrainingLevel> levels
    ) =>
        MissingAmongCurrentCodes(
            levels.Where(level => level.IsCurrent).Select(level => level.TrainingLevel.Code)
        );

    public static IReadOnlyList<string> MissingAmongCurrentCodes(
        IEnumerable<string> currentLevelCodes
    )
    {
        var held = currentLevelCodes.ToHashSet(StringComparer.Ordinal);
        return RequiredLevelCodes.Where(code => !held.Contains(code)).ToArray();
    }
}
