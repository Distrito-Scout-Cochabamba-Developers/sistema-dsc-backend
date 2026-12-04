namespace DSC.Application.Authorization;

/// <summary>
/// Roles que pueden consultar el catálogo administrativo para abrir y gestionar programaciones de módulos
/// (`role.code` / claim JWT <c>roles</c>).
/// </summary>
public static class SessionAdminRoles
{
    public const string Admin = SystemRoles.Admin;
    public const string DistrictSecretary = SystemRoles.DistrictSecretary;
    public const string AdultResourcesCoordinator = SystemRoles.AdultResourcesCoordinator;

    /// <summary>
    /// Valor de <c>[Authorize(Roles = ...)]</c>: cualquiera de los tres roles basta.
    /// </summary>
    public const string PolicyRoles = $"{Admin},{DistrictSecretary},{AdultResourcesCoordinator}";
}
