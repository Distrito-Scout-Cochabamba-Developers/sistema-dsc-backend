namespace DSC.Application.Authorization;

public sealed record SystemRole(string Code, string DisplayName);

/// <summary>
/// Catálogo único de los roles del sistema (`role.code` / claim JWT <c>roles</c>). Las clases por caso de
/// uso solo referencian estas constantes y el seeder crea cada rol con su nombre visible.
/// </summary>
public static class SystemRoles
{
    public const string Admin = "ADMIN";
    public const string DistrictDirector = "DISTRICT_DIRECTOR";
    public const string DistrictSecretary = "DISTRICT_SECRETARY";
    public const string AdultResourcesCoordinator = "ADULT_RESOURCES_COORDINATOR";
    public const string DistrictTrainingManager = "DISTRICT_TRAINING_MANAGER";

    public static readonly IReadOnlyList<SystemRole> All =
    [
        new(Admin, "Administrador del sistema"),
        new(DistrictDirector, "Director Distrital"),
        new(DistrictSecretary, "Secretaría Distrital"),
        new(AdultResourcesCoordinator, "Coordinador de Adultos en el Escultismo"),
        new(DistrictTrainingManager, "Responsable de Formación Distrital"),
    ];
}
