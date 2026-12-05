using System.Reflection;
using DSC.Api.Controllers;
using DSC.Application.Authorization;
using Microsoft.AspNetCore.Authorization;

namespace DSC.UnitTests.Application;

public class SystemRolesTests
{
    [Fact]
    public void EveryRoleUsedByAUseCaseOrAControllerIsInTheCatalog()
    {
        var catalog = SystemRoles.All.Select(role => role.Code).ToHashSet();

        var missing = UseCaseRoleCodes()
            .Concat(ControllerRoleCodes())
            .Where(used => !catalog.Contains(used.Code))
            .ToArray();

        Assert.Empty(missing);
    }

    [Fact]
    public void ControllerRoleCodesAreFoundOnClassesAndMethods()
    {
        var codes = ControllerRoleCodes().ToArray();

        Assert.Contains(("SecretariatInvitationsController", "DISTRICT_SECRETARY"), codes);
        Assert.Contains(("AdminCatalogController", "ADMIN"), codes);
        Assert.Contains(codes, used => used.Source.StartsWith("AdminCatalogController."));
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
    [InlineData("QUARTERMASTER", "Intendente")]
    [InlineData("FINANCE_COMMISSIONER", "Comisionada de Finanzas")]
    public void RoleHasItsDisplayName(string code, string displayName) =>
        Assert.Contains(new SystemRole(code, displayName), SystemRoles.All);

    private static IEnumerable<(string Source, string Code)> ControllerRoleCodes()
    {
        foreach (var type in typeof(SecretariatInvitationsController).Assembly.GetTypes())
        {
            var members = type.GetMethods(
                    BindingFlags.Public
                        | BindingFlags.NonPublic
                        | BindingFlags.Instance
                        | BindingFlags.Static
                        | BindingFlags.DeclaredOnly
                )
                .Select(method => ($"{type.Name}.{method.Name}", (MemberInfo)method))
                .Prepend((type.Name, type));

            foreach (var (source, member) in members)
            foreach (var authorize in member.GetCustomAttributes<AuthorizeAttribute>(false))
            foreach (
                var code in (authorize.Roles ?? "").Split(
                    ',',
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
                )
            )
                yield return (source, code);
        }
    }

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
