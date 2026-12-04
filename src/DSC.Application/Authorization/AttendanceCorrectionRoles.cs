namespace DSC.Application.Authorization;

/// <summary>
/// Rol que puede corregir una lista de asistencia ya anotada (`role.code` / claim JWT <c>roles</c>).
/// </summary>
public static class AttendanceCorrectionRoles
{
    public const string DistrictSecretary = CatalogAdminRoles.DistrictSecretary;

    /// <summary>
    /// Valor de <c>[Authorize(Roles = ...)]</c>: solo la Secretaría Distrital.
    /// </summary>
    public const string PolicyRoles = DistrictSecretary;
}
