namespace DSC.Application.Authorization;

/// <summary>
/// Roles que pueden realizar la confirmación de nivel y cerrar un cuadernillo como no aprobado
/// (`role.code` / claim JWT <c>roles</c>). ADMIN no participa en este caso de uso.
/// </summary>
public static class TrainingLevelConfirmationRoles
{
    public const string DistrictTrainingManager = "DISTRICT_TRAINING_MANAGER";
    public const string AdultResourcesCoordinator =
        TrainingLevelAdminRoles.AdultResourcesCoordinator;

    /// <summary>
    /// Valor de <c>[Authorize(Roles = ...)]</c>: cualquiera de los dos roles basta.
    /// </summary>
    public const string PolicyRoles = $"{DistrictTrainingManager},{AdultResourcesCoordinator}";
}
