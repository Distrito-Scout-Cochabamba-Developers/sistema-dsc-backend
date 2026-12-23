using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using DSC.Api.Controllers;
using DSC.Api.Conventions;
using DSC.Api.Middlewares;
using DSC.Application;
using DSC.Domain.Entities;
using DSC.Infrastructure;
using DSC.Infrastructure.Persistence;
using DSC.UnitTests.Application;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 3")]
public class OrganizationCatalogsHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );
    private RequirementsPostgres.DatabaseLease dbLease = null!;
    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;

    private sealed record ScoutGroupItem(long Id, string Name);

    private sealed record BranchItem(string Code, string Name);

    private sealed record ScoutPositionItem(short Id, string Name, string Description);

    public async Task InitializeAsync()
    {
        dbLease = await postgres.CreateDatabase(seed: false);
        db = dbLease.Context;
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(OrganizationCatalogsController).Assembly);
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(db.Database.GetConnectionString()!);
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

    public async Task DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        await dbLease.DisposeAsync();
    }

    private void AuthenticateAsLeader()
    {
        var token = new JwtSecurityToken(
            "test",
            "test",
            [new Claim("roles", "SCOUT_LEADER"), new Claim("personId", "42")],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            new JwtSecurityTokenHandler().WriteToken(token)
        );
    }

    [Theory]
    [InlineData("/api/v1/scout-groups")]
    [InlineData("/api/v1/branches")]
    [InlineData("/api/v1/scout-positions")]
    public async Task CatalogsRequireAuthentication(string path)
    {
        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ScoutGroups_ListsOnlyActiveGroupsOrderedByName()
    {
        db.ScoutGroups.AddRange(
            new ScoutGroup { Name = "Tunari" },
            new ScoutGroup { Name = "Brownsea" },
            new ScoutGroup { Name = "Cerrado", IsActive = false }
        );
        await db.SaveChangesAsync();
        AuthenticateAsLeader();

        var groups = await client.GetFromJsonAsync<ScoutGroupItem[]>("/api/v1/scout-groups");

        Assert.Equal(["Brownsea", "Tunari"], groups!.Select(g => g.Name));
        Assert.All(groups!, g => Assert.True(g.Id > 0));
    }

    [Fact]
    public async Task Branches_ListsTheFourBranchesByCodeInProgressionOrder()
    {
        AuthenticateAsLeader();

        var branches = await client.GetFromJsonAsync<BranchItem[]>("/api/v1/branches");

        Assert.Equal(
            [
                new BranchItem("CUBS", "Lobatos"),
                new BranchItem("SCOUTS", "Exploradores"),
                new BranchItem("VENTURERS", "Pioneros"),
                new BranchItem("ROVERS", "Rovers"),
            ],
            branches
        );
    }

    [Fact]
    public async Task ScoutPositions_ListsIdNameAndDescriptionInCatalogOrder()
    {
        db.ScoutPositions.AddRange(
            new ScoutPosition
            {
                Code = "UNIT_LEADER",
                Name = "Responsable de unidad",
                Description = "Incluye manada, tropa, unidad y clan",
            },
            new ScoutPosition
            {
                Code = "UNIT_ASSISTANT",
                Name = "Asistente de unidad",
                Description = "Incluye manada, tropa, unidad y clan",
            }
        );
        await db.SaveChangesAsync();
        AuthenticateAsLeader();

        var positions = await client.GetFromJsonAsync<ScoutPositionItem[]>(
            "/api/v1/scout-positions"
        );

        Assert.Equal(
            ["Responsable de unidad", "Asistente de unidad"],
            positions!.Select(p => p.Name)
        );
        Assert.All(
            positions!,
            p => Assert.Equal("Incluye manada, tropa, unidad y clan", p.Description)
        );
        Assert.All(positions!, p => Assert.True(p.Id > 0));
    }
}
