namespace DSC.Application.Authorization;

/// <summary>
/// Rol que lista y hace la confirmación de nivel (`role.code` / claim JWT <c>roles</c>). El Coordinador de
/// Adultos en el Escultismo no confirma: solo asigna niveles a mano, que es otro caso de uso.
/// </summary>
public static class TrainingLevelConfirmationRoles
{
    public const string DistrictTrainingManager = SystemRoles.DistrictTrainingManager;

    /// <summary>Valor de <c>[Authorize(Roles = ...)]</c>.</summary>
    public const string PolicyRoles = DistrictTrainingManager;
}
