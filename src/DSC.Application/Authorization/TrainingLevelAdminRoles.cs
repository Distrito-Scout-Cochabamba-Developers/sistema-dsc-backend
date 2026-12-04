namespace DSC.Application.Authorization;

/// <summary>
/// Roles que pueden administrar requisitos por nivel de formación (`role.code` / claim JWT `roles`).
/// </summary>
public static class TrainingLevelAdminRoles
{
    public const string AdultResourcesCoordinator = SystemRoles.AdultResourcesCoordinator;
    public const string DistrictDirector = SystemRoles.DistrictDirector;
    public const string DistrictSecretary = SystemRoles.DistrictSecretary;

    /// <summary>
    /// Valor de <c>[Authorize(Roles = ...)]</c>: cualquiera de los tres roles basta.
    /// </summary>
    public const string PolicyRoles =
        $"{AdultResourcesCoordinator},{DistrictDirector},{DistrictSecretary}";
}
