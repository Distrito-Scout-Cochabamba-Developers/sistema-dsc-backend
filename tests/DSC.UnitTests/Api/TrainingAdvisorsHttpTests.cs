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
/// Listado de Asesores Personales de Formación elegibles. Seam:
/// <c>GET /api/v1/training-advisors?search=</c>.
/// </summary>
[Collection("Training requirements PostgreSQL 4")]
public sealed class TrainingAdvisorsHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const string AdvisorsPath = "/api/v1/training-advisors";
    private const long DiegoEligible = 701;
    private const long JoseEligible = 702;
    private const long MariaEligibleNoGroup = 703;
    private const long JosefinaEligiblePena = 704;
    private const long AnaWithdrawnImIII = 705;
    private const long CarlosOnlyImIII = 706;
    private const long LuisOnlyAdvisor = 707;
    private const long EvaNoLevels = 708;

    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );

    private RequirementsPostgres.DatabaseLease dbLease = null!;
    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;

    private sealed record AdvisorItem(long PersonId, string FullName, string? ScoutGroup);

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

    [Fact]
    public async Task AnonymousRequestIsUnauthorized()
    {
        using var response = await client.GetAsync(AdvisorsPath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedUserWithoutPersonIdIsForbidden()
    {
        Authenticate(personId: null);

        using var response = await client.GetAsync(AdvisorsPath);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            "urn:dsc:authorization:forbidden",
            json.RootElement.GetProperty("type").GetString()
        );
    }

    [Fact]
    public async Task ListsOnlyEligibleAdvisorsFromAnyGroupExcludingCurrentLeader()
    {
        Authenticate(DiegoEligible);

        var advisors = await GetOkAsync();

        Assert.Equal(
            [
                new AdvisorItem(MariaEligibleNoGroup, "María Aramayo", null),
                new AdvisorItem(JosefinaEligiblePena, "Josefina Pena", "Grupo Tunari"),
                new AdvisorItem(JoseEligible, "José Peña Quiroga", "Grupo La Salle"),
            ],
            advisors
        );
        Assert.DoesNotContain(advisors, a => a.PersonId == DiegoEligible);
        Assert.DoesNotContain(advisors, a => a.PersonId == AnaWithdrawnImIII);
        Assert.DoesNotContain(advisors, a => a.PersonId == CarlosOnlyImIII);
        Assert.DoesNotContain(advisors, a => a.PersonId == LuisOnlyAdvisor);
        Assert.DoesNotContain(advisors, a => a.PersonId == EvaNoLevels);
    }

    [Fact]
    public async Task IneligibleLeaderSeesAllEligibleAdvisorsIncludingSameGroupAndOtherGroups()
    {
        Authenticate(EvaNoLevels);

        var advisors = await GetOkAsync();

        Assert.Equal(
            [MariaEligibleNoGroup, DiegoEligible, JosefinaEligiblePena, JoseEligible],
            advisors.Select(a => a.PersonId)
        );
        var diego = Assert.Single(advisors, a => a.PersonId == DiegoEligible);
        Assert.Equal("Grupo Tunari", diego.ScoutGroup);
    }

    [Fact]
    public async Task SearchMatchesIgnoringCaseAndAccentsWhileDistinguishingEnyeAndN()
    {
        Authenticate(EvaNoLevels);

        var withEnye = await GetOkAsync("jose peña");
        Assert.Equal(JoseEligible, Assert.Single(withEnye).PersonId);

        var withN = await GetOkAsync("PENA");
        Assert.Equal(JosefinaEligiblePena, Assert.Single(withN).PersonId);

        var accented = await GetOkAsync("maria");
        Assert.Equal(MariaEligibleNoGroup, Assert.Single(accented).PersonId);

        var whitespaceSearch = await GetOkAsync("   ");
        Assert.Equal(4, whitespaceSearch.Length);
    }

    private async Task<AdvisorItem[]> GetOkAsync(string? search = null)
    {
        var path = search is null
            ? AdvisorsPath
            : $"{AdvisorsPath}?search={Uri.EscapeDataString(search)}";
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return JsonSerializer.Deserialize<AdvisorItem[]>(
            body,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
        )!;
    }

    private void Authenticate(long? personId)
    {
        var claims = new List<Claim> { new("roles", "SCOUT_LEADER"), new("sub", "800") };
        if (personId is not null)
            claims.Add(new Claim("personId", personId.Value.ToString()));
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

    private Task SeedAsync() =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO training_line (code, name) VALUES ('PJ', 'Programa de Jóvenes'), ('AE', 'Adultos en el Escultismo')
                ON CONFLICT (code) DO NOTHING;
            INSERT INTO training_level (id, code, name, training_line_id)
                SELECT l.id, l.code, l.name, line.id FROM training_line line,
                    (VALUES (952, 'IM III', 'Insignia de Madera III', 'PJ'),
                            (953, 'ASESOR_PERSONAL_FORMACION', 'Asesor Personal de Formación', 'AE')) AS l(id, code, name, line_code)
                WHERE line.code = l.line_code;
            INSERT INTO scout_group (id, name) VALUES (50, 'Grupo La Salle'), (51, 'Grupo Tunari');
            INSERT INTO scout_position (code, name, description) VALUES ('UNIT_LEADER', 'Responsable de unidad', 'Unidad');
            INSERT INTO person (id, id_card, first_name, first_last_name, second_last_name, person_status_id)
                SELECT p.id, p.ci, p.nombre, p.apellido, p.apellido2, s.id FROM person_status s,
                    (VALUES (701, '9100701', 'Diego', 'Flores', NULL),
                            (702, '9100702', 'José', 'Peña', 'Quiroga'),
                            (703, '9100703', 'María', 'Aramayo', NULL),
                            (704, '9100704', 'Josefina', 'Pena', NULL),
                            (705, '9100705', 'Ana', 'Quispe', NULL),
                            (706, '9100706', 'Carlos', 'Paz', NULL),
                            (707, '9100707', 'Luis', 'Vidal', NULL),
                            (708, '9100708', 'Eva', 'Luna', NULL),
                            (709, '9100709', 'Rita', 'Gomez', NULL)) AS p(id, ci, nombre, apellido, apellido2)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible)
                VALUES (701, false), (702, false), (703, false), (704, false), (705, false), (706, false), (707, false), (708, false);
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT 809, 709, 'rita', 'rita@example.test', 'hash', id FROM user_status WHERE code = 'ACTIVE';
            INSERT INTO scout_affiliation (person_id, scout_group_id, branch_id, scout_position_id, valid_from, valid_until, is_primary)
                SELECT a.person_id, a.group_id, (SELECT id FROM branch WHERE code = 'SCOUTS'), (SELECT id FROM scout_position LIMIT 1),
                    a.desde::date, a.hasta::date, a.primary_flag
                FROM (VALUES
                    (701, 50, '2018-01-01', '2020-12-31', true),
                    (701, 51, '2021-01-01', NULL, true),
                    (702, 50, '2022-01-01', NULL, true),
                    (703, 50, '2017-01-01', '2019-12-31', true),
                    (704, 51, '2023-01-01', NULL, true),
                    (708, 51, '2023-01-01', NULL, true)
                ) AS a(person_id, group_id, desde, hasta, primary_flag);
            INSERT INTO scout_leader_training_level
                (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at,
                 withdrawal_reason, withdrawn_by_user_id, withdrawn_at)
            VALUES
                -- Elegibles: 701, 702, 703, 704
                (701, 952, 'MANUAL_REGISTRATION', '2023-03-01', 809, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                (701, 953, 'MANUAL_REGISTRATION', '2024-03-01', 809, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (702, 952, 'MANUAL_REGISTRATION', '2023-03-01', 809, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                (702, 953, 'MANUAL_REGISTRATION', '2024-03-01', 809, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (703, 952, 'MANUAL_REGISTRATION', '2023-03-01', 809, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                (703, 953, 'MANUAL_REGISTRATION', '2024-03-01', 809, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (704, 952, 'MANUAL_REGISTRATION', '2023-03-01', 809, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                (704, 953, 'MANUAL_REGISTRATION', '2024-03-01', 809, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                -- Ana (705): IM III retirado -> no elegible
                (705, 953, 'MANUAL_REGISTRATION', '2024-03-01', 809, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (705, 952, 'MANUAL_REGISTRATION', '2023-03-01', 809, '2023-03-01T12:00:00Z', 'Error', 809, '2025-01-01T12:00:00Z'),
                -- Carlos (706): solo IM III -> no elegible
                (706, 952, 'MANUAL_REGISTRATION', '2023-03-01', 809, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                -- Luis (707): solo Asesor -> no elegible
                (707, 953, 'MANUAL_REGISTRATION', '2024-03-01', 809, '2024-03-01T12:00:00Z', NULL, NULL, NULL);
            """
        );
}
