namespace DSC.Application.DTOs;

/// <summary>
/// Módulo de formación para catálogo de módulos y deep link de asistencia (`TrainingModule.Code`).
/// </summary>
public record class TrainingModuleDto(
    long Id,
    string Name,
    string? Description,
    IReadOnlyList<TrainingLineDto> TrainingLines
);

/// <summary>Nivel cuyo mínimo obligatorio supera los elegibles que quedan en su línea.</summary>
public record class UnreachableLevelDto(
    string Code,
    string Name,
    string TrainingLineCode,
    int MinMandatoryModulesCount,
    int EligibleInLineCount
);

/// <param name="UnreachableLevels">Niveles a los que esta edición les quitó un elegible y no alcanzan su mínimo.</param>
public record class UpdatedTrainingModuleDto(
    long Id,
    string Name,
    string? Description,
    IReadOnlyList<TrainingLineDto> TrainingLines,
    IReadOnlyList<UnreachableLevelDto> UnreachableLevels
) : TrainingModuleDto(Id, Name, Description, TrainingLines);
