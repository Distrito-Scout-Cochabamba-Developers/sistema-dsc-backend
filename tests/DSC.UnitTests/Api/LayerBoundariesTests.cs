using System.Reflection;
using DSC.Api.Controllers;
using DSC.Infrastructure;

namespace DSC.UnitTests.Api;

public class LayerBoundariesTests
{
    [Fact]
    public void ApiClassesReceiveNeitherInfrastructureNorEntityFrameworkTypes()
    {
        var infrastructure = typeof(DependencyInjection).Assembly;

        var violations =
            from type in typeof(CalendarController).Assembly.GetTypes()
            from method in type.GetConstructors(All)
                .Concat<MethodBase>(type.GetMethods(All).Where(method => method.IsPublic))
            from parameter in method.GetParameters()
            let dependency = parameter.ParameterType
            where
                dependency.Assembly == infrastructure
                || dependency.Namespace?.StartsWith("Microsoft.EntityFrameworkCore") == true
            select $"{type.Name}: {dependency.Name}";

        Assert.Empty(violations.Distinct());
    }

    private const BindingFlags All =
        BindingFlags.Instance
        | BindingFlags.Static
        | BindingFlags.Public
        | BindingFlags.NonPublic
        | BindingFlags.DeclaredOnly;
}
