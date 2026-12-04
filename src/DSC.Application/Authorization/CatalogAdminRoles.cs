namespace DSC.Application.Authorization;

/// <summary>
/// Roles que pueden administrar el catálogo de módulos curricular (`role.code` / claim JWT `roles`).
/// </summary>
public static class CatalogAdminRoles
{
    public const string Admin = SystemRoles.Admin;
    public const string DistrictSecretary = SystemRoles.DistrictSecretary;

    /// <summary>
    /// Valor de <c>[Authorize(Roles = ...)]</c>: cualquiera de los dos roles basta.
    /// </summary>
    public const string PolicyRoles = $"{Admin},{DistrictSecretary}";
}
