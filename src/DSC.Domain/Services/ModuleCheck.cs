using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.ValueObjects;

namespace DSC.Domain.Services;

/// <summary>Módulo aprobado de un dirigente, con los niveles en que ya está usado o comprometido.</summary>
public sealed record ApprovedModule(
    long ModuleId,
    string Name,
    DateOnly ApprovalDate,
    IReadOnlyCollection<TrainingLineId> Lines,
    IReadOnlyCollection<TrainingLevelId> UsedInLevels
);

/// <param name="Mandatory">Según la lista del nivel del cotejo; otro nivel puede tratarlo distinto.</param>
public sealed record PresentableModule(
    long ModuleId,
    string Name,
    bool Mandatory,
    DateOnly ApprovalDate
);

public sealed record ModuleRequirement(int MinMandatory, int Total);

/// <summary>
/// Cotejo informativo de los módulos de un dirigente con el requisito de un nivel. Nunca bloquea un envío.
/// </summary>
/// <param name="Requirement">Null si el nivel no tiene requisito configurado.</param>
public sealed record ModuleCheck(
    DateOnly AsOf,
    ModuleRequirement? Requirement,
    IReadOnlyList<PresentableModule> Modules
)
{
    public int MandatoryCount => Modules.Count(x => x.Mandatory);
    public int TotalCount => Modules.Count;
    public bool? MeetsRequirement =>
        Requirement is { } requirement
            ? MandatoryCount >= requirement.MinMandatory && TotalCount >= requirement.Total
            : null;

    /// <param name="level">Nivel del cuadernillo, cargado con sus requisitos.</param>
    /// <param name="approved">Aprobaciones del dirigente; un módulo puede repetirse.</param>
    /// <returns>El cotejo con todos los módulos presentables para el nivel.</returns>
    public static ModuleCheck Calculate(
        TrainingLevel level,
        IEnumerable<ApprovedModule> approved,
        DateOnly asOf
    )
    {
        var requirement = level.Requirements.SingleOrDefault(x =>
            x.RequirementType == TrainingLevelRequirement.ModulesType
        );
        var mandatoryIds = (requirement?.MandatoryModules ?? [])
            .Select(x => x.TrainingModuleId)
            .ToHashSet();

        return new ModuleCheck(
            asOf,
            requirement is null
                ? null
                : new ModuleRequirement(
                    requirement.MinMandatoryModulesCount,
                    requirement.TotalModulesCount
                ),
            [
                .. approved
                    .Where(IsPresentable)
                    .GroupBy(x => x.ModuleId)
                    .Select(x => x.MaxBy(module => module.ApprovalDate)!)
                    .Select(x => new PresentableModule(
                        x.ModuleId,
                        x.Name,
                        mandatoryIds.Contains(x.ModuleId),
                        x.ApprovalDate
                    ))
                    .OrderByDescending(x => x.Mandatory)
                    .ThenBy(x => x.Name, StringComparer.Ordinal)
                    .ThenBy(x => x.ModuleId),
            ]
        );

        bool IsPresentable(ApprovedModule module) =>
            PresentableModuleEvaluator.IsPresentableForLevel(
                new PresentableModuleCandidate(
                    module.ApprovalDate,
                    module.Lines,
                    mandatoryIds.Contains(module.ModuleId),
                    module.UsedInLevels
                ),
                level.Id,
                level.TrainingLineId,
                asOf
            );
    }

    /// <summary>Cotejo de solo los módulos elegidos.</summary>
    /// <exception cref="ModuleNotPresentableException">400: alguno está repetido o no es presentable.</exception>
    public ModuleCheck Present(IReadOnlyCollection<long> moduleIds)
    {
        var chosen = moduleIds.ToHashSet();
        var presented = Modules.Where(x => chosen.Contains(x.ModuleId)).ToArray();
        if (presented.Length != moduleIds.Count)
            throw new ModuleNotPresentableException();
        return this with { Modules = presented };
    }
}
