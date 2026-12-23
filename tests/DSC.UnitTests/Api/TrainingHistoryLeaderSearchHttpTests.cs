using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using DSC.Api;
using DSC.Api.Controllers;
using DSC.Api.Conventions;
using DSC.Api.Middlewares;
using DSC.Application;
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

/// <summary>
/// Búsqueda de dirigentes para consultar su historial formativo. Seam:
/// <c>GET /api/v1/training-history/leaders?search=&amp;limit=</c>.
/// </summary>
[Collection("Training requirements PostgreSQL 5")]
public sealed class TrainingHistoryLeaderSearchHttpTests(RequirementsPostgres postgres)
    : IAsyncLifetime
{
    private const string SearchPath = "/api/v1/training-history/leaders";
    private const long AnaRojas = 720;
    private const long JosePena = 721;
    private const long JosefinaPena = 722;
    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );

    private static readonly Actor Diego = new(801, 701, "SCOUT_LEADER");
    private static readonly Actor Sara = new(803, 703, "DISTRICT_SECRETARY");
    private static readonly Actor Carla = new(804, 704, "ADULT_RESOURCES_COORDINATOR");
    private static readonly Actor Rita = new(806, 708, "DISTRICT_TRAINING_MANAGER");

    private RequirementsPostgres.DatabaseLease dbLease = null!;
    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;

    private sealed record Actor(long UserId, long PersonId, string Role);

    private sealed record LeaderResult(
        long PersonId,
        string FullName,
        string Ci,
        string? GroupName
    );

    private static readonly Dictionary<string, Actor> Readers = new()
    {
        ["DISTRICT_SECRETARY"] = Sara,
        ["ADULT_RESOURCES_COORDINATOR"] = Carla,
        ["DISTRICT_TRAINING_MANAGER"] = Rita,
    };

    public async Task InitializeAsync()
    {
        dbLease = await postgres.CreateDatabase(seed: false);
        db = dbLease.Context;
        await SeedAsync();
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(FilesController).Assembly);
        builder.Services.AddApplication();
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
        client?.Dispose();
        if (app is not null)
            await app.DisposeAsync();
        if (db is not null)
            await dbLease.DisposeAsync();
    }

    private Task SeedAsync() =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO scout_group (id, name) VALUES (50, 'Grupo 5 San Andrés'), (51, 'Grupo Tunari');
            INSERT INTO scout_position (code, name, description) VALUES ('UNIT_LEADER', 'Responsable de unidad', 'Unidad');
            INSERT INTO person (id, id_card, first_name, first_last_name, second_last_name, person_status_id, formation_condition)
                SELECT p.id, p.ci, p.nombre, p.apellido, p.apellido2, s.id, p.condicion FROM person_status s,
                    (VALUES (701, '9100701', 'Diego', 'Flores', NULL, 'LEADER'),
                            (703, '9100703', 'Sara', 'Vidal', NULL, NULL),
                            (704, '9100704', 'Carla', 'Mendez', NULL, NULL),
                            (708, '9100708', 'Rita', 'Paz', NULL, NULL),
                            (720, '6543210', 'Ana', 'Rojas', NULL, 'LEADER'),
                            (721, '7654321', 'José', 'Peña', 'Quiroga', 'LEADER'),
                            (722, '6543299', 'Josefina', 'PENA', NULL, 'LEADER'),
                            (723, '6543211', 'Jose', 'Penaloza', NULL, 'ROVER'),
                            (724, '6543212', 'Pedro', 'Peña', NULL, NULL)) AS p(id, ci, nombre, apellido, apellido2, condicion)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible) VALUES (701, false), (720, false), (721, false), (722, false);
            INSERT INTO scout_affiliation (person_id, scout_group_id, branch_id, scout_position_id, valid_from, valid_until, is_primary)
                SELECT a.person_id, a.group_id, (SELECT id FROM branch WHERE code = 'CUBS'), (SELECT id FROM scout_position LIMIT 1),
                    a.desde::date, a.hasta::date, true
                FROM (VALUES (720, 51, '2018-01-01', '2020-12-31'), (720, 50, '2021-01-01', NULL)) AS a(person_id, group_id, desde, hasta);
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT u.id, u.person_id, u.username, u.username || '@example.test', 'hash', s.id FROM user_status s,
                    (VALUES (801, 701, 'diego'), (803, 703, 'sara'), (804, 704, 'carla'), (806, 708, 'rita'))
                        AS u(id, person_id, username)
                WHERE s.code = 'ACTIVE';
            """
        );

    private Task SeedManyLeadersAsync(int count) =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id, formation_condition)
                SELECT 1000 + n, '88000' || n, 'Leonor', 'Limachi', s.id, 'LEADER'
                FROM person_status s, generate_series(1, {0}) AS n WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible)
                SELECT 1000 + n, false FROM generate_series(1, {0}) AS n;
            """,
            count
        );

    private void Authenticate(Actor actor)
    {
        var claims = new List<Claim>
        {
            new("roles", actor.Role),
            new("sub", actor.UserId.ToString()),
            new("personId", actor.PersonId.ToString()),
        };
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

    private Task<HttpResponseMessage> SearchAsync(string search, int? limit = null) =>
        client.GetAsync(
            $"{SearchPath}?search={Uri.EscapeDataString(search)}"
                + (limit is null ? "" : $"&limit={limit}")
        );

    private async Task<LeaderResult[]> SearchOkAsync(string search, int? limit = null)
    {
        using var response = await SearchAsync(search, limit);
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync()
        );
        Assert.True(response.Headers.CacheControl!.NoStore);
        return (await response.Content.ReadFromJsonAsync<LeaderResult[]>())!;
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string type
    )
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, body);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(type, json.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public async Task CommonLeaderIsForbidden()
    {
        Authenticate(Diego);

        using var response = await SearchAsync("6543210");

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    [Fact]
    public async Task AnonymousRequestIsUnauthorized()
    {
        using var response = await SearchAsync("6543210");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("DISTRICT_SECRETARY")]
    [InlineData("DISTRICT_TRAINING_MANAGER")]
    [InlineData("ADULT_RESOURCES_COORDINATOR")]
    public async Task ReaderFindsLeaderWithoutAccountByCiPrefix(string role)
    {
        Authenticate(Readers[role]);

        var results = await SearchOkAsync("654321");

        var ana = Assert.Single(results);
        Assert.Equal(new LeaderResult(AnaRojas, "Ana Rojas", "6543210", "Grupo 5 San Andrés"), ana);
    }

    [Fact]
    public async Task CiMatchesOnlyFromTheStart()
    {
        Authenticate(Rita);

        Assert.Empty(await SearchOkAsync("543210"));
    }

    [Fact]
    public async Task NameMatchesAnyPartIgnoringCaseAndAccentsAndOnlyLeaders()
    {
        Authenticate(Sara);

        var results = await SearchOkAsync("PEÑA");

        var jose = Assert.Single(results);
        Assert.Equal(JosePena, jose.PersonId);
        Assert.Equal("José Peña Quiroga", jose.FullName);
        Assert.Null(jose.GroupName);
    }

    [Fact]
    public async Task EnyeAndNAreDifferentLetters()
    {
        Authenticate(Sara);

        Assert.Equal(JosefinaPena, Assert.Single(await SearchOkAsync("pena")).PersonId);
        Assert.Equal(JosePena, Assert.Single(await SearchOkAsync("peña")).PersonId);
    }

    [Fact]
    public async Task FullNameMatchesAcrossFirstAndLastName()
    {
        Authenticate(Carla);

        var results = await SearchOkAsync("jose peña q");

        Assert.Equal(JosePena, Assert.Single(results).PersonId);
    }

    [Fact]
    public async Task LimitCapsTheNumberOfResults()
    {
        Authenticate(Rita);

        Assert.Single(await SearchOkAsync("jos", limit: 1));
    }

    [Fact]
    public async Task DefaultLimitIsTen()
    {
        await SeedManyLeadersAsync(12);
        Authenticate(Rita);

        Assert.Equal(10, (await SearchOkAsync("limachi")).Length);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("  ab  ")]
    [InlineData("")]
    public async Task SearchShorterThanThreeCharactersIsRejected(string search)
    {
        Authenticate(Sara);

        using var response = await SearchAsync(search);

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:training-history:search-too-short"
        );
    }
}
