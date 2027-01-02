namespace DSC.Application.Authorization;

/// <summary>Roles que registran y retiran a mano niveles de formación.</summary>
public static class TrainingLevelGrantRoles
{
    public static readonly IReadOnlyCollection<string> All =
    [
        SystemRoles.DistrictTrainingManager,
        SystemRoles.AdultResourcesCoordinator,
    ];
}
