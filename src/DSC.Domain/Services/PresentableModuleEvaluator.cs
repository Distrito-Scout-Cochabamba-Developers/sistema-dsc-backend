using DSC.Domain.Entities;
using DSC.Domain.ValueObjects;

namespace DSC.Domain.Services;

public sealed record PresentableModuleCandidate(
    DateOnly? ApprovalDate,
    IReadOnlyCollection<TrainingLineId> Lines,
    bool Mandatory,
    IReadOnlyCollection<TrainingLevelId> UsedInLevels
);

public static class PresentableModuleEvaluator
{
    public const int MaxAgeYears = 2;

    public static bool IsPresentable(PresentableModuleCandidate module, DateOnly asOf) =>
        IsWithinAge(module, asOf) && (module.Mandatory || module.UsedInLevels.Count == 0);

    public static bool IsPresentable(PresentableModuleCandidate module, TimeProvider clock) =>
        IsPresentable(module, BoliviaToday(clock));

    public static bool IsPresentableForLevel(
        PresentableModuleCandidate module,
        TrainingLevelId levelId,
        TrainingLineId levelLineId,
        TimeProvider clock
    ) => IsPresentableForLevel(module, levelId, levelLineId, BoliviaToday(clock));

    public static bool IsPresentableForLevel(
        PresentableModuleCandidate module,
        TrainingLevelId levelId,
        TrainingLineId levelLineId,
        DateOnly asOf
    ) =>
        module.Lines.Contains(levelLineId)
        && IsWithinAge(module, asOf)
        && (module.Mandatory || module.UsedInLevels.All(used => used == levelId));

    private static bool IsWithinAge(PresentableModuleCandidate module, DateOnly asOf) =>
        module.ApprovalDate is { } approvalDate
        && approvalDate >= asOf.AddYears(-MaxAgeYears)
        && approvalDate <= asOf;

    private static DateOnly BoliviaToday(TimeProvider clock) =>
        DateOnly.FromDateTime(
            clock.GetUtcNow().ToOffset(TrainingModuleSession.BoliviaOffset).DateTime
        );
}
