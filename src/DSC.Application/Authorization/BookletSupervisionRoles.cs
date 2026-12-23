namespace DSC.Application.Authorization;

/// <summary>
/// Roles que pueden conformar la Comisión Revisora y supervisar el avance y los plazos de todos los
/// cuadernillos (`role.code` / claim JWT <c>roles</c>). ADMIN no participa en este caso de uso.
/// </summary>
public static class BookletSupervisionRoles
{
    public const string DistrictTrainingManager = SystemRoles.DistrictTrainingManager;
    public const string AdultResourcesCoordinator = SystemRoles.AdultResourcesCoordinator;

    /// <summary>
    /// Valor de <c>[Authorize(Roles = ...)]</c>: cualquiera de los dos roles basta.
    /// </summary>
    public const string PolicyRoles = $"{DistrictTrainingManager},{AdultResourcesCoordinator}";

    public static readonly IReadOnlyCollection<string> All =
    [
        DistrictTrainingManager,
        AdultResourcesCoordinator,
    ];
}
