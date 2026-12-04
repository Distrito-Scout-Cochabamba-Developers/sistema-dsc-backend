using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using DSC.Api;
using DSC.Api.Conventions;
using DSC.Api.Middlewares;
using DSC.Application;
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
/// Ejemplo de uso de <see cref="IResourceAccessGuard"/> sobre HTTP: el recurso de un dirigente solo
/// lo abre su dueño (<c>personId</c> del JWT) o un rol privilegiado; si no, 403 Problem Details con
/// <c>type</c> estable. No usa base de datos: el guard solo depende del usuario actual.
/// </summary>
public class ResourceAuthorizationHttpTests : IAsyncLifetime
{
    private const string Director = "DISTRICT_DIRECTOR";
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
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(ExampleLeaderResourceController).Assembly);
        builder.Services.AddApplication();
        builder.Services.AddApi();
        builder
            .Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new()
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = Key,
                    ValidIssuer = "test",
                    ValidAudience = "test",
                    RoleClaimType = "roles",
                    ClockSkew = TimeSpan.Zero,
                };
            });
        builder.Services.AddAuthorization();
        app = builder.Build();
        app.UseMiddleware<GlobalExceptionHandlingMiddleware>();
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

    private void Authenticate(long personId, params string[] roles)
    {
        var claims = roles
            .Select(role => new Claim("roles", role))
            .Append(new Claim("sub", "1"))
            .Append(new Claim("personId", personId.ToString()));
        var token = new JwtSecurityToken(
            "test",
            "test",
            claims,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            new JwtSecurityTokenHandler().WriteToken(token)
        );
    }

    [Fact]
    public async Task Owner_ReadsOwnResource()
    {
        Authenticate(personId: 41, "SCOUT_LEADER");

        using var response = await client.GetAsync("/api/v1/examples/leaders/41/resource");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PrivilegedRole_ReadsAnotherLeadersResource()
    {
        Authenticate(personId: 1, Director);

        using var response = await client.GetAsync("/api/v1/examples/leaders/41/resource");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("SCOUT_LEADER")]
    [InlineData("ADMIN")]
    public async Task OtherLeaderWithoutPrivilegedRole_Gets403ProblemDetailsWithStableType(
        string role
    )
    {
        Authenticate(personId: 99, role);

        using var response = await client.GetAsync("/api/v1/examples/leaders/41/resource");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);
        Assert.Equal(
            "urn:dsc:authorization:forbidden",
            json.RootElement.GetProperty("type").GetString()
        );
        Assert.Equal(403, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Acceso denegado", json.RootElement.GetProperty("title").GetString());
        // No filtra datos del recurso ni de su dueño.
        Assert.DoesNotContain("41", json.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task WithoutToken_Gets401BeforeReachingTheGuard()
    {
        using var response = await client.GetAsync("/api/v1/examples/leaders/41/resource");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (app is not null)
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}

/// <summary>Endpoint de ejemplo: el recurso de un dirigente lo abre su dueño o el Director Distrital.</summary>
[Authorize]
[ApiController]
[Route("v1/examples/leaders/{personId:long}/resource")]
public sealed class ExampleLeaderResourceController(IResourceAccessGuard guard) : ControllerBase
{
    [HttpGet]
    public IActionResult Get([FromRoute] long personId)
    {
        guard.EnsureCanAccess(personId, "DISTRICT_DIRECTOR");
        return Ok(new { personId });
    }
}
