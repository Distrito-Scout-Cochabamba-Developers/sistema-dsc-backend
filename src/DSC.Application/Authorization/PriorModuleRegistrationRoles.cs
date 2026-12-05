namespace DSC.Application.Authorization;

/// <summary>Roles que registran manualmente módulos aprobados antes del sistema.</summary>
public static class PriorModuleRegistrationRoles
{
    public const string DistrictTrainingManager = SystemRoles.DistrictTrainingManager;

    public const string PolicyRoles = DistrictTrainingManager;

    public static readonly IReadOnlyCollection<string> All = [DistrictTrainingManager];
}
