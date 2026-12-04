namespace DSC.Application.Authorization;

public static class FileAccessRoles
{
    public static readonly IReadOnlyCollection<string> Privileged =
    [
        SystemRoles.Admin,
        SystemRoles.DistrictSecretary,
    ];
}
