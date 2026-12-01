using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using DSC.Api;
using DSC.Api.Controllers;
using DSC.Api.Conventions;
using DSC.Api.Middlewares;
using DSC.Application;
using DSC.Application.DTOs;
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
using Npgsql;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL")]
public class TrainingSessionCreationHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const string CreateSessionUrl = "/api/v1/admin/modules/1/sessions";
    private const string ListModulesUrl = "/api/v1/admin/modules";
    private const string ListLinesUrl = "/api/v1/admin/training-lines";
    private const string CreateModuleUrl = "/api/v1/admin/modules";
    private static readonly SymmetricSecurityKey Key = new(new byte[32]);

    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;
    private long operatorUserId;
    private readonly FixedClock clock = new(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero)); // 10:00 -04:00

    public async Task InitializeAsync()
    {
        db = await postgres.CreateDatabase();
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        var activePersonStatus = await db.PersonStatuses.SingleAsync(x => x.Code == "ACTIVE");
        var activeUserStatus = await db.UserStatuses.SingleAsync(x => x.Code == "ACTIVE");
        var user = new User
        {
            Username = "cae.test",
            Email = "cae.test@example.test",
            UserStatus = activeUserStatus,
            Person = new Person
            {
                IdCard = "88112233",
                FirstName = "Daniel",
                FirstLastName = "Vargas",
                PersonStatus = activePersonStatus,
            },
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        operatorUserId = user.Id;

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(AdminCatalogController).Assembly);
        builder.Services.AddApplication();
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddInfrastructure(db.Database.GetConnectionString()!);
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
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    RoleClaimType = "roles",
                };
            });
        builder.Services.AddAuthorization();
        app = builder.Build();
        app.UseMiddleware<GlobalExceptionHandlingMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        client = new HttpClient
        {
            BaseAddress = new Uri(
                app.Services.GetRequiredService<IServer>()
                    .Features.Get<IServerAddressesFeature>()!
                    .Addresses.Single()
            ),
        };
    }

    [Theory]
    [InlineData("ADMIN")]
    [InlineData("DISTRICT_SECRETARY")]
    [InlineData("ADULT_RESOURCES_COORDINATOR")]
    public async Task AuthorizedRoles_CanOpenCatalogAndScheduleSessionInPlannedStatus(string role)
    {
        Authenticate(role, userId: operatorUserId);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(ListModulesUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(ListLinesUrl)).StatusCode);

        using var response = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        Assert.Equal("SCHEDULED", dto.Status);

        var history = await db
            .TrainingModuleSessionStatusHistories.Include(h => h.Status)
            .SingleAsync(h => h.TrainingModuleSessionId == dto.Id);
        Assert.Equal("PLANNED", history.Status.Code);
        Assert.Equal(operatorUserId, history.ChangedByUserId);
    }

    [Theory]
    [InlineData("BRANCH_COMMISSIONER")]
    [InlineData("SCOUT_LEADER")]
    [InlineData("YOUTH_PROGRAM_COORDINATOR")]
    [InlineData("DISTRICT_DIRECTOR")]
    public async Task UnauthorizedRoles_ReceiveForbiddenWhenSchedulingSession(string role)
    {
        Authenticate(role);
        using var response = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdultResourcesCoordinator_CannotMutateCatalogModules()
    {
        Authenticate("ADULT_RESOURCES_COORDINATOR", userId: operatorUserId);

        using var createModule = await client.PostAsJsonAsync(
            CreateModuleUrl,
            new
            {
                name = "Módulo no autorizado",
                description = "",
                trainingLineCodes = new[] { "AE" },
            }
        );

        Assert.Equal(HttpStatusCode.Forbidden, createModule.StatusCode);
    }

    [Fact]
    public async Task PastDateTimeInBolivia_Returns400ProblemDetails()
    {
        Authenticate("ADULT_RESOURCES_COORDINATOR", userId: operatorUserId);

        using var response = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-01",
                        startTime = "09:30:00",
                        endTime = "12:00:00",
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Contains("pasada", problem?.Detail, StringComparison.OrdinalIgnoreCase);
    }

    private void Authenticate(string role, long? userId = null)
    {
        var claims = new List<Claim> { new("roles", role) };
        if (userId is long id)
            claims.Add(new Claim("sub", id.ToString()));

        var token = new JwtSecurityToken(
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            new JwtSecurityTokenHandler().WriteToken(token)
        );
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (app is not null)
            await app.DisposeAsync();
        if (db is not null)
            await db.DisposeAsync();
    }
}
