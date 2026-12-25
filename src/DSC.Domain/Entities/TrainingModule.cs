using DSC.Domain.ValueObjects;

namespace DSC.Domain.Entities;

/// <summary>
/// Catálogo de módulos general de módulos de formación curricular estándar.
/// </summary>
public class TrainingModule
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    // Navegación
    public ICollection<TrainingModuleLine> ModuleLines { get; set; } = [];
    public ICollection<TrainingModuleSession> Sessions { get; set; } = [];
    public ICollection<TrainingModuleLessonPlanTemplate> LessonPlanTemplates { get; set; } = [];
    public ICollection<TrainingLevelMandatoryModule> MandatoryForLevelRequirements
    {
        get;
        private set;
    } = [];

    public bool BelongsTo(TrainingLineId lineId) =>
        ModuleLines.Any(link => link.TrainingLineId == lineId);

    /// <summary>Niveles activos que lo exigen como obligatorio; fuera de la línea del nivel no se puede presentar.</summary>
    public IReadOnlyList<TrainingLevel> MandatoryLevels() =>
        MandatoryForLevelRequirements
            .Select(link => link.TrainingLevelRequirement)
            .Where(requirement =>
                requirement.RequirementType == TrainingLevelRequirement.ModulesType
            )
            .Select(requirement => requirement.TrainingLevel)
            .Where(level => level.IsActive && BelongsTo(level.TrainingLineId))
            .OrderBy(level => level.TrainingLineId)
            .ThenBy(level => level.Id)
            .ToArray();
}
