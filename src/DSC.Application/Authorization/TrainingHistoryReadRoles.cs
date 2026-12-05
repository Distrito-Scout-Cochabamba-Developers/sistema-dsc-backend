namespace DSC.Application.Authorization;

/// <summary>Roles que ven el historial formativo de cualquier dirigente; el dirigente solo ve el suyo.</summary>
public static class TrainingHistoryReadRoles
{
    public static readonly IReadOnlyCollection<string> All =
    [
        SystemRoles.DistrictSecretary,
        SystemRoles.DistrictTrainingManager,
        SystemRoles.AdultResourcesCoordinator,
    ];
}
