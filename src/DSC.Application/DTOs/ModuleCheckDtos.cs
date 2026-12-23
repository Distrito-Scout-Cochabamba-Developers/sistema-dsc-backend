using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;

namespace DSC.Application.DTOs;

public record class ModuleRequirementDto(int MinMandatory, int Total);

/// <param name="Kind"><c>MANDATORY</c> o <c>VOLUNTARY</c>, según la lista del nivel del cuadernillo.</param>
public record class CheckedModuleDto(
    long ModuleId,
    string Name,
    string Kind,
    DateOnly ApprovalDate
);

/// <param name="Requirement">Null si el nivel no tiene requisito configurado.</param>
/// <param name="MeetsRequirement">Informativo; null si no hay requisito.</param>
public record class ModuleCheckDto(
    DateOnly AsOf,
    string LevelCode,
    ModuleRequirementDto? Requirement,
    IReadOnlyList<CheckedModuleDto> Modules,
    int MandatoryCount,
    int TotalCount,
    bool? MeetsRequirement
)
{
    public static ModuleCheckDto From(string levelCode, ModuleCheck check) =>
        new(
            check.AsOf,
            levelCode,
            check.Requirement is { } requirement
                ? new ModuleRequirementDto(requirement.MinMandatory, requirement.Total)
                : null,
            [
                .. check.Modules.Select(x => new CheckedModuleDto(
                    x.ModuleId,
                    x.Name,
                    KindOf(x.Mandatory),
                    x.ApprovalDate
                )),
            ],
            check.MandatoryCount,
            check.TotalCount,
            check.MeetsRequirement
        );

    public static ModuleCheckDto From(string levelCode, SubmissionModuleCheck check) =>
        new(
            check.AsOf,
            levelCode,
            check is { MinMandatoryModulesCount: { } minimum, TotalModulesCount: { } total }
                ? new ModuleRequirementDto(minimum, total)
                : null,
            [
                .. check
                    .Modules.OrderByDescending(x => x.Mandatory)
                    .ThenBy(x => x.Name, StringComparer.Ordinal)
                    .ThenBy(x => x.TrainingModuleId)
                    .Select(x => new CheckedModuleDto(
                        x.TrainingModuleId,
                        x.Name,
                        KindOf(x.Mandatory),
                        x.ApprovalDate
                    )),
            ],
            check.Modules.Count(x => x.Mandatory),
            check.Modules.Count,
            check.MeetsRequirement
        );

    private static string KindOf(bool mandatory) =>
        mandatory ? TrainingModuleKindCodes.Mandatory : TrainingModuleKindCodes.Voluntary;
}
