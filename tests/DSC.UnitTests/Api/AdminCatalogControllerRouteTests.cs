using System.Reflection;
using DSC.Api;
using DSC.Api.Controllers;
using DSC.Application.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace DSC.UnitTests.Api;

public class AdminCatalogControllerRouteTests
{
    [Fact]
    public void Controller_ShouldRequireSessionAdminRolesUnderV1Admin()
    {
        var route = typeof(AdminCatalogController).GetCustomAttribute<RouteAttribute>();
        var authorize = typeof(AdminCatalogController).GetCustomAttribute<AuthorizeAttribute>();

        Assert.Equal("v1/admin", route?.Template);
        Assert.Equal(SessionAdminRoles.PolicyRoles, authorize?.Roles);
        var tags = typeof(AdminCatalogController).GetCustomAttribute<TagsAttribute>();
        Assert.Equal(OpenApiTags.Modules, tags?.Tags.Single());
    }

    [Theory]
    [InlineData(nameof(AdminCatalogController.CreateModule))]
    [InlineData(nameof(AdminCatalogController.UpdateModule))]
    [InlineData(nameof(AdminCatalogController.DeleteModule))]
    public void CatalogWriteEndpoints_ShouldRemainRestrictedToCatalogAdminRoles(string actionName)
    {
        var method = typeof(AdminCatalogController).GetMethod(actionName);
        var authorize = method?.GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal(CatalogAdminRoles.PolicyRoles, authorize?.Roles);
    }

    [Fact]
    public void CreateModuleSession_ShouldBeHttpPostUnderModules()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.CreateModuleSession)
        );
        var httpPost = method?.GetCustomAttribute<HttpPostAttribute>();
        Assert.Equal("modules/{id:long}/sessions", httpPost?.Template);
    }

    [Fact]
    public void ListAdminSessions_ShouldBeHttpGetUnderSessions()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.ListSessions)
        );
        var httpGet = method?.GetCustomAttribute<HttpGetAttribute>();
        Assert.Equal("sessions", httpGet?.Template);
    }

    [Fact]
    public void ListModuleSessions_ShouldBeHttpGetUnderModules()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.ListModuleSessions)
        );
        var httpGet = method?.GetCustomAttribute<HttpGetAttribute>();
        Assert.Equal("modules/{id:long}/sessions", httpGet?.Template);
    }

    [Fact]
    public void UpdateSession_ShouldBeHttpPutUnderSessions()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.UpdateSession)
        );
        var httpPut = method?.GetCustomAttribute<HttpPutAttribute>();
        Assert.Equal("sessions/{id:long}", httpPut?.Template);
    }

    [Fact]
    public void CancelSession_ShouldBeHttpPostUnderSessionsCancel()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.CancelSession)
        );
        var httpPost = method?.GetCustomAttribute<HttpPostAttribute>();
        Assert.Equal("sessions/{id:long}/cancel", httpPost?.Template);
        Assert.Null(method?.GetCustomAttribute<AuthorizeAttribute>());
    }

    [Fact]
    public void SearchInstructorCandidates_ShouldBeHttpGetUnderInstructorsCandidates()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.SearchInstructorCandidates)
        );
        var httpGet = method?.GetCustomAttribute<HttpGetAttribute>();
        Assert.Equal("instructors/candidates", httpGet?.Template);
    }

    [Fact]
    public void Attendance_ShouldUseAttendanceOpenApiTag()
    {
        var tags = typeof(AttendanceController).GetCustomAttribute<TagsAttribute>();
        Assert.Equal(OpenApiTags.Attendance, tags?.Tags.Single());
    }

    [Fact]
    public void AdminTrainingLevelsController_ShouldRequireTrainingLevelAdminRolesUnderV1AdminTrainingLevels()
    {
        var route = typeof(AdminTrainingLevelsController).GetCustomAttribute<RouteAttribute>();
        var authorize =
            typeof(AdminTrainingLevelsController).GetCustomAttribute<AuthorizeAttribute>();

        Assert.Equal("v1/admin/training-levels", route?.Template);
        Assert.Equal(TrainingLevelAdminRoles.PolicyRoles, authorize?.Roles);
        var tags = typeof(AdminTrainingLevelsController).GetCustomAttribute<TagsAttribute>();
        Assert.Equal(OpenApiTags.TrainingLevels, tags?.Tags.Single());
    }

    [Fact]
    public void Create_ShouldBeHttpPostModules()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.CreateModule)
        );
        var httpPost = method?.GetCustomAttribute<HttpPostAttribute>();
        Assert.Equal("modules", httpPost?.Template);
    }

    [Fact]
    public void ListLines_ShouldBeHttpGetTrainingLines()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.ListTrainingLines)
        );
        Assert.Equal("training-lines", method?.GetCustomAttribute<HttpGetAttribute>()?.Template);
    }

    [Fact]
    public void ListFacilities_ShouldBeHttpGetFacilities()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.ListFacilities)
        );
        Assert.Equal("facilities", method?.GetCustomAttribute<HttpGetAttribute>()?.Template);
    }

    [Fact]
    public void Delete_ShouldBeHttpDeleteModulesById()
    {
        var method = typeof(AdminCatalogController).GetMethod(
            nameof(AdminCatalogController.DeleteModule)
        );
        var httpDelete = method?.GetCustomAttribute<HttpDeleteAttribute>();
        Assert.Equal("modules/{id:long}", httpDelete?.Template);
    }
}
