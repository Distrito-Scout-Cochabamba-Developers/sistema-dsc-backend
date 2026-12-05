using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using DSC.Application.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace DSC.UnitTests.Api;

/// <summary>
/// Contrato HTTP de las constantes de roles por caso de uso: se montan en endpoints de prueba con
/// <c>[Authorize(Roles = ...PolicyRoles)]</c>, igual que los controladores reales, y se verifica quién
/// pasa (200), quién no tiene el rol (403) y quién no se autentica (401).
/// </summary>
public class UseCaseRolesHttpTests : IAsyncLifetime
{
    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );
    private WebApplication app = null!;
    private HttpClient client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder
            .Services.AddControllers()
            .AddApplicationPart(typeof(UseCaseRolesProbeController).Assembly);
        builder
            .Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new()
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = Key,
                    ValidateIssuer = true,
                    ValidIssuer = "test",
                    ValidateAudience = true,
                    ValidAudience = "test",
                    ValidateLifetime = true,
                    RoleClaimType = "roles",
                    ClockSkew = TimeSpan.Zero,
                };
            });
        builder.Services.AddAuthorization();
        app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        var address = app
            .Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();
        client = new HttpClient { BaseAddress = new Uri(address) };
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    private void Authenticate(string role)
    {
        var token = new JwtSecurityToken(
            "test",
            "test",
            [new Claim("roles", role)],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            new JwtSecurityTokenHandler().WriteToken(token)
        );
    }

    [Theory]
    [InlineData("DISTRICT_TRAINING_MANAGER", HttpStatusCode.OK)]
    [InlineData("ADULT_RESOURCES_COORDINATOR", HttpStatusCode.OK)]
    [InlineData("DISTRICT_SECRETARY", HttpStatusCode.Forbidden)]
    [InlineData("ADMIN", HttpStatusCode.Forbidden)]
    [InlineData("SCOUT_LEADER", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    public async Task LevelConfirmation_IsRestrictedToTrainingManagerAndAdultsCoordinator(
        string? role,
        HttpStatusCode expected
    )
    {
        if (role is not null)
            Authenticate(role);

        using var response = await client.GetAsync("/authorization-probe/level-confirmation");

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("DISTRICT_SECRETARY", HttpStatusCode.OK)]
    [InlineData("ADULT_RESOURCES_COORDINATOR", HttpStatusCode.OK)]
    [InlineData("DISTRICT_TRAINING_MANAGER", HttpStatusCode.Forbidden)]
    [InlineData("ADMIN", HttpStatusCode.Forbidden)]
    [InlineData("SCOUT_LEADER", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    public async Task AttendanceRegistration_IsRestrictedToSecretariatAndAdultsCoordinator(
        string? role,
        HttpStatusCode expected
    )
    {
        if (role is not null)
            Authenticate(role);

        using var response = await client.GetAsync("/authorization-probe/attendance-registration");

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("DISTRICT_SECRETARY", HttpStatusCode.OK)]
    [InlineData("ADULT_RESOURCES_COORDINATOR", HttpStatusCode.Forbidden)]
    [InlineData("DISTRICT_TRAINING_MANAGER", HttpStatusCode.Forbidden)]
    [InlineData("ADMIN", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    public async Task AttendanceCorrection_IsRestrictedToSecretariat(
        string? role,
        HttpStatusCode expected
    )
    {
        if (role is not null)
            Authenticate(role);

        using var response = await client.GetAsync("/authorization-probe/attendance-correction");

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("DISTRICT_TRAINING_MANAGER", HttpStatusCode.OK)]
    [InlineData("ADULT_RESOURCES_COORDINATOR", HttpStatusCode.OK)]
    [InlineData("DISTRICT_SECRETARY", HttpStatusCode.Forbidden)]
    [InlineData("ADMIN", HttpStatusCode.Forbidden)]
    [InlineData("SCOUT_LEADER", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    public async Task BookletSupervision_IsRestrictedToTrainingManagerAndAdultsCoordinator(
        string? role,
        HttpStatusCode expected
    )
    {
        if (role is not null)
            Authenticate(role);

        using var response = await client.GetAsync("/authorization-probe/booklet-supervision");

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("DISTRICT_TRAINING_MANAGER", HttpStatusCode.OK)]
    [InlineData("ADULT_RESOURCES_COORDINATOR", HttpStatusCode.Forbidden)]
    [InlineData("DISTRICT_SECRETARY", HttpStatusCode.Forbidden)]
    [InlineData("ADMIN", HttpStatusCode.Forbidden)]
    [InlineData("SCOUT_LEADER", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    public async Task PriorModuleRegistration_IsRestrictedToTrainingManager(
        string? role,
        HttpStatusCode expected
    )
    {
        if (role is not null)
            Authenticate(role);

        using var response = await client.GetAsync(
            "/authorization-probe/prior-module-registration"
        );

        Assert.Equal(expected, response.StatusCode);
    }
}

[ApiController]
[Route("authorization-probe")]
public class UseCaseRolesProbeController : ControllerBase
{
    [HttpGet("level-confirmation")]
    [Authorize(Roles = TrainingLevelConfirmationRoles.PolicyRoles)]
    public IActionResult LevelConfirmation() => Ok();

    [HttpGet("attendance-registration")]
    [Authorize(Roles = AttendanceRegistrationRoles.PolicyRoles)]
    public IActionResult AttendanceRegistration() => Ok();

    [HttpGet("attendance-correction")]
    [Authorize(Roles = AttendanceCorrectionRoles.PolicyRoles)]
    public IActionResult AttendanceCorrection() => Ok();

    [HttpGet("prior-module-registration")]
    [Authorize(Roles = PriorModuleRegistrationRoles.PolicyRoles)]
    public IActionResult PriorModuleRegistration() => Ok();

    [HttpGet("booklet-supervision")]
    [Authorize(Roles = BookletSupervisionRoles.PolicyRoles)]
    public IActionResult BookletSupervision() => Ok();
}
