using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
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
/// Seams: <c>GET /api/v1/leaders/{personId}/training-levels</c> y
/// <c>GET /api/v1/leaders/{personId}/training-advisor-eligibility</c>.
/// Ana tiene vigentes Asesor Personal de Formación e IM I-II, e IM III retirado; Diego tiene ambos vigentes.
/// </summary>
[Collection("Training requirements PostgreSQL 6")]
public sealed class LeaderTrainingLevelsHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const long AnaPerson = 705;
    private const long DiegoPerson = 701;
    private const long MissingPerson = 799;
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 14, 20, 0, TimeSpan.Zero);
    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );

    private static readonly Actor Ana = new(805, AnaPerson, "SCOUT_LEADER");
    private static readonly Actor Diego = new(801, DiegoPerson, "SCOUT_LEADER");
    private static readonly Actor Rita = new(806, 708, "DISTRICT_TRAINING_MANAGER");

    public static TheoryData<string> ReaderRoles =>
        ["DISTRICT_SECRETARY", "DISTRICT_TRAINING_MANAGER", "ADULT_RESOURCES_COORDINATOR"];

    private RequirementsPostgres.DatabaseLease dbLease = null!;
    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;

    private sealed record Actor(long UserId, long PersonId, string Role);

    private sealed record PersonRef(long PersonId, string FullName);

    private sealed record Withdrawal(
        string Reason,
        DateTimeOffset WithdrawnAt,
        PersonRef WithdrawnBy
    );

    private sealed record Level(
        long Id,
        string LevelCode,
        string LevelName,
        string LineCode,
        string GrantedOn,
        DateTimeOffset GrantedAt,
        string Origin,
        PersonRef GrantedBy,
        long? CertificateFileId,
        bool Current,
        Withdrawal? Withdrawal
    );

    private sealed record Eligibility(long PersonId, bool Eligible, string[] MissingLevelCodes);

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private static string LevelsPath(long personId) =>
        $"/api/v1/leaders/{personId}/training-levels";

    private static string EligibilityPath(long personId) =>
        $"/api/v1/leaders/{personId}/training-advisor-eligibility";

    [Fact]
    public async Task OwnerSeesCurrentAndWithdrawnLevelsWithOrigin()
    {
        Authenticate(Ana);

        var response = await client.GetAsync(LevelsPath(AnaPerson));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var levels = (await response.Content.ReadFromJsonAsync<Level[]>())!;
        Assert.Equal(
            ["ASESOR_PERSONAL_FORMACION", "IM I-II", "IM III"],
            levels.Select(l => l.LevelCode)
        );
        var advisor = levels[0];
        Assert.Equal("Asesor Personal de Formación", advisor.LevelName);
        Assert.Equal("AE", advisor.LineCode);
        Assert.Equal("2025-08-10", advisor.GrantedOn);
        Assert.Equal(new DateTimeOffset(2025, 8, 11, 12, 0, 0, TimeSpan.Zero), advisor.GrantedAt);
        Assert.Equal(3, levels.Select(l => l.Id).Where(id => id > 0).Distinct().Count());
        Assert.Equal("MANUAL_REGISTRATION", advisor.Origin);
        Assert.Equal(new PersonRef(708, "Rita Paz"), advisor.GrantedBy);
        Assert.Equal(9301, advisor.CertificateFileId);
        Assert.True(advisor.Current);
        Assert.Null(advisor.Withdrawal);
        Assert.Equal("LEVEL_CONFIRMATION", levels[1].Origin);
        var withdrawn = levels[2];
        Assert.False(withdrawn.Current);
        Assert.Equal(
            new Withdrawal(
                "Otorgado por error",
                new DateTimeOffset(2026, 11, 2, 15, 0, 0, TimeSpan.Zero),
                new PersonRef(708, "Rita Paz")
            ),
            withdrawn.Withdrawal
        );
    }

    [Theory]
    [MemberData(nameof(ReaderRoles))]
    public async Task ReaderRolesSeeAnyLeaderLevels(string role)
    {
        Authenticate(new Actor(806, 708, role));

        var response = await client.GetAsync(LevelsPath(DiegoPerson));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var levels = (await response.Content.ReadFromJsonAsync<Level[]>())!;
        Assert.Equal(2, levels.Length);
    }

    [Fact]
    public async Task LeaderWithoutLevelsGetsEmptyList()
    {
        Authenticate(Rita);

        var levels = await client.GetFromJsonAsync<Level[]>(LevelsPath(702));

        Assert.Empty(levels!);
    }

    [Theory]
    [InlineData(DiegoPerson)]
    [InlineData(MissingPerson)]
    public async Task AnotherLeaderIsForbiddenWithoutRevealingExistence(long personId)
    {
        Authenticate(Ana);

        foreach (var path in new[] { LevelsPath(personId), EligibilityPath(personId) })
        {
            var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("urn:dsc:authorization:forbidden", (await ProblemAsync(response)).Type);
        }
    }

    [Fact]
    public async Task ReaderGetsNotFoundForMissingLeader()
    {
        Authenticate(Rita);

        foreach (var path in new[] { LevelsPath(MissingPerson), EligibilityPath(MissingPerson) })
        {
            var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(
                "urn:dsc:training-history:leader-not-found",
                (await ProblemAsync(response)).Type
            );
        }
    }

    [Fact]
    public async Task AnonymousIsUnauthorized()
    {
        var response = await client.GetAsync(LevelsPath(AnaPerson));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task EligibilityIgnoresWithdrawnImIII()
    {
        Authenticate(Ana);

        var response = await client.GetAsync(EligibilityPath(AnaPerson));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var eligibility = (await response.Content.ReadFromJsonAsync<Eligibility>())!;
        Assert.Equal(AnaPerson, eligibility.PersonId);
        Assert.False(eligibility.Eligible);
        Assert.Equal(["IM III"], eligibility.MissingLevelCodes);
    }

    [Fact]
    public async Task LeaderWithAdvisorLevelAndImIIIIsEligible()
    {
        Authenticate(Rita);

        var eligibility = await client.GetFromJsonAsync<Eligibility>(EligibilityPath(DiegoPerson));

        Assert.True(eligibility!.Eligible);
        Assert.Empty(eligibility.MissingLevelCodes);
    }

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
        builder.Configuration["FileStorage:RootPath"] = Path.GetTempPath();
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(FilesController).Assembly);
        builder.Services.AddSingleton<TimeProvider>(new FixedClock(Now));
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
            INSERT INTO training_line (code, name) VALUES ('PJ', 'Programa de Jóvenes'), ('AE', 'Adultos en el Escultismo')
                ON CONFLICT (code) DO NOTHING;
            INSERT INTO training_level (id, code, name, training_line_id)
                SELECT l.id, l.code, l.name, line.id FROM training_line line,
                    (VALUES (951, 'IM I-II', 'Insignia de Madera I-II', 'PJ'),
                            (952, 'IM III', 'Insignia de Madera III', 'PJ'),
                            (953, 'ASESOR_PERSONAL_FORMACION', 'Asesor Personal de Formación', 'AE')) AS l(id, code, name, line_code)
                WHERE line.code = l.line_code;
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT p.id, p.ci, p.nombre, p.apellido, s.id FROM person_status s,
                    (VALUES (701, '9100701', 'Diego', 'Flores'),
                            (702, '9100702', 'Eva', 'Luna'),
                            (705, '9100705', 'Ana', 'Quispe'),
                            (708, '9100708', 'Rita', 'Paz')) AS p(id, ci, nombre, apellido)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible) VALUES (701, false), (702, false), (705, false);
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT u.id, u.person_id, u.username, u.username || '@example.test', 'hash', s.id FROM user_status s,
                    (VALUES (801, 701, 'diego'), (805, 705, 'ana'), (806, 708, 'rita')) AS u(id, person_id, username)
                WHERE s.code = 'ACTIVE';
            INSERT INTO file (id, original_name, storage_path, mime_type, purpose, file_size_bytes, uploaded_by_user_id)
                VALUES (9301, 'nivel.pdf', 'files/nivel.pdf', 'application/pdf', 'TRAINING_LEVEL_CERTIFICATE', 1024, 806);
            INSERT INTO scout_leader_training_level
                (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at, certificate_file_id,
                 withdrawal_reason, withdrawn_by_user_id, withdrawn_at)
            VALUES
                (705, 953, 'MANUAL_REGISTRATION', '2025-08-10', 806, '2025-08-11T12:00:00Z', 9301, NULL, NULL, NULL),
                (705, 951, 'LEVEL_CONFIRMATION', '2024-05-01', 806, '2024-05-01T12:00:00Z', NULL, NULL, NULL, NULL),
                (705, 952, 'MANUAL_REGISTRATION', '2026-10-01', 806, '2026-10-01T12:00:00Z', NULL,
                    'Otorgado por error', 806, '2026-11-02T15:00:00Z'),
                (701, 952, 'MANUAL_REGISTRATION', '2023-03-01', 806, '2023-03-01T12:00:00Z', NULL, NULL, NULL, NULL),
                (701, 953, 'MANUAL_REGISTRATION', '2024-03-01', 806, '2024-03-01T12:00:00Z', NULL, NULL, NULL, NULL);
            """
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

    private static async Task<ProblemDetails> ProblemAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>())!;
}
