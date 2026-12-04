namespace DSC.Application.Authorization;

/// <summary>
/// Roles privilegiados que pueden descargar cualquier archivo con la regla de acceso por defecto
/// (`role.code` / claim JWT <c>roles</c>).
/// </summary>
public static class FileAccessRoles
{
    public static readonly IReadOnlyCollection<string> Privileged =
    [
        CatalogAdminRoles.Admin,
        CatalogAdminRoles.DistrictSecretary,
    ];
}
