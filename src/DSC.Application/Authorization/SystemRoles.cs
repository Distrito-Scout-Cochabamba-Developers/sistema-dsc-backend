namespace DSC.Application.Authorization;

public sealed record SystemRole(string Code, string DisplayName);

public static class SystemRoles
{
    public const string Admin = "ADMIN";
    public const string DistrictDirector = "DISTRICT_DIRECTOR";
    public const string DistrictSecretary = "DISTRICT_SECRETARY";
    public const string AdultResourcesCoordinator = "ADULT_RESOURCES_COORDINATOR";
    public const string DistrictTrainingManager = "DISTRICT_TRAINING_MANAGER";
    public const string CommunicationsOfficer = "COMMUNICATIONS_OFFICER";
    public const string FinanceCommissioner = "FINANCE_COMMISSIONER";
    public const string YouthProgramCoordinator = "YOUTH_PROGRAM_COORDINATOR";
    public const string Quartermaster = "QUARTERMASTER";
    public const string OperationsOfficer = "OPERATIONS_OFFICER";
    public const string BranchCommissioner = "BRANCH_COMMISSIONER";

    public static readonly IReadOnlyList<SystemRole> All =
    [
        new(Admin, "Administrador del sistema"),
        new(DistrictDirector, "Director Distrital"),
        new(DistrictSecretary, "Secretaría Distrital"),
        new(AdultResourcesCoordinator, "Coordinador de Adultos en el Escultismo"),
        new(DistrictTrainingManager, "Responsable de Formación Distrital"),
        new(CommunicationsOfficer, "Responsable de Comunicaciones"),
        new(FinanceCommissioner, "Comisionada de Finanzas"),
        new(YouthProgramCoordinator, "Coordinador de Programa de Jóvenes"),
        new(Quartermaster, "Intendente"),
        new(OperationsOfficer, "Responsable de Operaciones"),
        new(BranchCommissioner, "Comisionado de Rama"),
    ];
}
