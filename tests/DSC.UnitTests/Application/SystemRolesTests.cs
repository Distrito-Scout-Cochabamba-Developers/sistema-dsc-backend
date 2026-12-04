using System.Reflection;
using DSC.Application.Authorization;

namespace DSC.UnitTests.Application;

public class SystemRolesTests
{
    [Fact]
    public void EveryRoleUsedByAUseCaseIsInTheCatalog()
    {
        var catalog = SystemRoles.All.Select(role => role.Code).ToHashSet();

        var missing = UseCaseRoleCodes().Where(used => !catalog.Contains(used.Code)).ToArray();

        Assert.Empty(missing);
    }

    [Fact]
    public void UseCaseRoleCodesAreFoundByReflection()
    {
        Assert.Contains(
            ("TrainingLevelConfirmationRoles.PolicyRoles", "DISTRICT_TRAINING_MANAGER"),
            UseCaseRoleCodes()
        );
        Assert.Contains(("FileAccessRoles.Privileged", "DISTRICT_SECRETARY"), UseCaseRoleCodes());
    }

    [Fact]
    public void CatalogCodesAreUniqueAndEveryRoleHasADisplayName()
    {
        Assert.Equal(
            SystemRoles.All.Count,
            SystemRoles.All.Select(role => role.Code).Distinct().Count()
        );
        Assert.All(
            SystemRoles.All,
            role => Assert.False(string.IsNullOrWhiteSpace(role.DisplayName))
        );
    }

    [Theory]
    [InlineData("ADMIN", "Administrador del sistema")]
    [InlineData("DISTRICT_DIRECTOR", "Director Distrital")]
    [InlineData("DISTRICT_TRAINING_MANAGER", "Responsable de Formación Distrital")]
    public void RoleHasItsDisplayName(string code, string displayName) =>
        Assert.Contains(new SystemRole(code, displayName), SystemRoles.All);

    private static IEnumerable<(string Source, string Code)> UseCaseRoleCodes()
    {
        var useCaseClasses = typeof(SystemRoles)
            .Assembly.GetTypes()
            .Where(type =>
                type.Namespace == typeof(SystemRoles).Namespace
                && type is { IsAbstract: true, IsSealed: true }
                && type != typeof(SystemRoles)
            );

        foreach (var type in useCaseClasses)
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var codes = field.GetValue(null) switch
            {
                string value => value.Split(',', StringSplitOptions.TrimEntries),
                IEnumerable<string> values => values,
                _ => [],
            };
            foreach (var code in codes)
                yield return ($"{type.Name}.{field.Name}", code);
        }
    }
}
