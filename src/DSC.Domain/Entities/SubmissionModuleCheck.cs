using DSC.Domain.Services;

namespace DSC.Domain.Entities;

/// <summary>
/// Cotejo guardado con una versión del tercer envío. No cambia aunque después cambien el historial del
/// dirigente o el requisito del nivel.
/// </summary>
public class SubmissionModuleCheck
{
    public long SubmissionId { get; private set; }
    public DateOnly AsOf { get; private set; }
    public int? MinMandatoryModulesCount { get; private set; }
    public int? TotalModulesCount { get; private set; }
    public bool? MeetsRequirement { get; private set; }

    public ICollection<PresentedModule> Modules { get; private set; } = [];

    private SubmissionModuleCheck() { }

    internal static SubmissionModuleCheck From(ModuleCheck check) =>
        new()
        {
            AsOf = check.AsOf,
            MinMandatoryModulesCount = check.Requirement?.MinMandatory,
            TotalModulesCount = check.Requirement?.Total,
            MeetsRequirement = check.MeetsRequirement,
            Modules = [.. check.Modules.Select(PresentedModule.From)],
        };
}

/// <summary>Módulo presentado en una versión del tercer envío, con los datos que tenía entonces.</summary>
public class PresentedModule
{
    public long SubmissionId { get; private set; }
    public long TrainingModuleId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public bool Mandatory { get; private set; }
    public DateOnly ApprovalDate { get; private set; }

    private PresentedModule() { }

    internal static PresentedModule From(PresentableModule module) =>
        new()
        {
            TrainingModuleId = module.ModuleId,
            Name = module.Name,
            Mandatory = module.Mandatory,
            ApprovalDate = module.ApprovalDate,
        };
}
