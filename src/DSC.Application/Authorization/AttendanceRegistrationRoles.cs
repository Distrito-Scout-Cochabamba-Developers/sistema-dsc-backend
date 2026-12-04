namespace DSC.Application.Authorization;

/// <summary>
/// Roles que pueden anotar la lista de asistencia de una sesión (`role.code` / claim JWT <c>roles</c>).
/// El Disertante de la sesión también puede anotarla, pero no por rol: se resuelve por recurso.
/// </summary>
public static class AttendanceRegistrationRoles
{
    public const string DistrictSecretary = CatalogAdminRoles.DistrictSecretary;
    public const string AdultResourcesCoordinator =
        TrainingLevelAdminRoles.AdultResourcesCoordinator;

    /// <summary>
    /// Valor de <c>[Authorize(Roles = ...)]</c>: cualquiera de los dos roles basta.
    /// </summary>
    public const string PolicyRoles = $"{DistrictSecretary},{AdultResourcesCoordinator}";
}
