using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using DSC.Api;
using DSC.Api.BackgroundJobs;
using DSC.Api.Controllers;
using DSC.Api.Conventions;
using DSC.Api.Middlewares;
using DSC.Application;
using DSC.Application.Authorization;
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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace DSC.UnitTests.Api;

public abstract class ReviewCommissionHttpHost(RequirementsPostgres postgres) : IAsyncLifetime
{
    protected const string MembersPath = "/api/v1/review-commission/members";
    protected const string CandidatesPath = "/api/v1/review-commission/candidates";
    protected const string InvitationsPath = "/api/v1/review-commission/invitations";
    protected const string MyInvitationsPath = "/api/v1/me/review-commission/invitations";
    protected const string MyNotificationsPath = "/api/v1/me/notifications";

    protected const long AnaEligible = 801;
    protected const long LuisEligible = 802;
    protected const long JoseEligiblePena = 803;
    protected const long JosefinaEligiblePena = 804;
    protected const long CarlosOnlyImIII = 805;
    protected const long EvaOnlyAdvisor = 806;
    protected const long SofiaWithdrawnImIII = 807;
    protected const long MartaManagerPerson = 808;
    protected const long OscarCoordinatorPerson = 809;
    protected const long NonLeaderPerson = 810;

    protected const long AnaUser = 901;
    protected const long LuisUser = 902;
    protected const long MartaManagerUser = 908;
    protected const long OscarCoordinatorUser = 909;

    protected static readonly DateTimeOffset InitialNow = new(2027, 2, 1, 14, 0, 0, TimeSpan.Zero);

    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );

    protected readonly MutableClock Clock = new(InitialNow);
    private RequirementsPostgres.DatabaseLease dbLease = null!;
    protected ScoutDbContext db = null!;
    protected WebApplication app = null!;
    protected HttpClient client = null!;

    protected virtual Dictionary<string, string?> ExtraConfiguration => [];

    protected sealed record PersonItem(long PersonId, string FullName);

    protected sealed record ChangeItem(
        string Status,
        PersonItem? ChangedBy,
        DateTime ChangedAt,
        string? Reason
    );

    protected sealed record MembershipItem(
        long Id,
        PersonItem Person,
        string Status,
        DateTime InvitedAt,
        DateTime ExpiresAt,
        ChangeItem[] Changes
    );

    protected sealed record CandidateItem(long PersonId, string FullName, string? ScoutGroup);

    protected sealed record NotificationItem(
        long Id,
        string Type,
        string Text,
        string Link,
        DateTime CreatedAt,
        bool IsRead
    );

    protected sealed class MutableClock(DateTimeOffset initial) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = initial;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    public async Task InitializeAsync()
    {
        dbLease = await postgres.CreateDatabase(seed: false);
        db = dbLease.Context;
        await SeedAsync();

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        if (ExtraConfiguration.Count > 0)
            builder.Configuration.AddInMemoryCollection(ExtraConfiguration);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(NotificationsController).Assembly);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(db.Database.GetConnectionString()!);
        builder.Services.AddApi();
        builder.Services.AddSingleton(sp =>
            ActivatorUtilities.CreateInstance<DailyAlertRunner>(sp, builder.Services)
        );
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

    protected ScoutDbContext OpenSeparateDb() => postgres.Open(db.Database.GetConnectionString()!);

    protected HttpClient CreateClient(long? userId, long? personId, params string[] roles)
    {
        var created = new HttpClient { BaseAddress = client.BaseAddress };
        if (userId is not null || personId is not null || roles.Length > 0)
            created.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                CreateToken(userId, personId, roles)
            );
        return created;
    }

    protected void Authenticate(long? userId, long? personId, params string[] roles) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(userId, personId, roles)
        );

    protected void ClearAuthentication() => client.DefaultRequestHeaders.Authorization = null;

    protected void AuthenticateManager() =>
        Authenticate(
            MartaManagerUser,
            MartaManagerPerson,
            BookletSupervisionRoles.DistrictTrainingManager
        );

    protected void AuthenticateCoordinator() =>
        Authenticate(
            OscarCoordinatorUser,
            OscarCoordinatorPerson,
            BookletSupervisionRoles.AdultResourcesCoordinator
        );

    protected async Task<MembershipItem> InviteOkAsync(long personId)
    {
        using var response = await client.PostAsJsonAsync(InvitationsPath, new { personId });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, body);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return Deserialize<MembershipItem>(body);
    }

    protected static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
        )!;

    protected static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string? type
    )
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == status,
            $"Expected {(int)status}, got {(int)response.StatusCode}: {body}"
        );
        using var json = JsonDocument.Parse(body);
        Assert.Equal((int)status, json.RootElement.GetProperty("status").GetInt32());
        if (type is not null)
            Assert.Equal(type, json.RootElement.GetProperty("type").GetString());
    }

    private static string CreateToken(long? userId, long? personId, params string[] roles)
    {
        var claims = new List<Claim>();
        if (userId is not null)
            claims.Add(new Claim("sub", userId.Value.ToString()));
        if (personId is not null)
            claims.Add(new Claim("personId", personId.Value.ToString()));
        foreach (var role in roles)
            claims.Add(new Claim("roles", role));
        var token = new JwtSecurityToken(
            "test",
            "test",
            claims,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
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
                    (VALUES (801, '9200801', 'Ana', 'Aramayo', NULL),
                            (802, '9200802', 'Luis', 'Flores', NULL),
                            (803, '9200803', 'José', 'Peña', 'Quiroga'),
                            (804, '9200804', 'Josefina', 'Pena', NULL),
                            (805, '9200805', 'Carlos', 'Paz', NULL),
                            (806, '9200806', 'Eva', 'Luna', NULL),
                            (807, '9200807', 'Sofía', 'Quispe', NULL),
                            (808, '9200808', 'Marta', 'Soria', NULL),
                            (809, '9200809', 'Óscar', 'Vidal', NULL),
                            (810, '9200810', 'Nora', 'Salinas', NULL)) AS p(id, ci, nombre, apellido, apellido2)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible)
                VALUES (801, false), (802, false), (803, false), (804, false), (805, false), (806, false), (807, false);
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT u.id, u.person_id, u.username, u.username || '@example.test', 'hash', s.id
                FROM user_status s,
                    (VALUES (901, 801, 'ana'),
                            (902, 802, 'luis'),
                            (908, 808, 'marta'),
                            (909, 809, 'oscar')) AS u(id, person_id, username)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_affiliation (person_id, scout_group_id, branch_id, scout_position_id, valid_from, valid_until, is_primary)
                SELECT a.person_id, a.group_id, (SELECT id FROM branch WHERE code = 'SCOUTS'), (SELECT id FROM scout_position LIMIT 1),
                    a.desde::date, a.hasta::date, a.primary_flag
                FROM (VALUES
                    (801, 50, '2021-01-01', NULL, true),
                    (802, 51, '2022-01-01', NULL, true),
                    (803, 50, '2018-01-01', '2020-12-31', true),
                    (804, 51, '2023-01-01', NULL, true)
                ) AS a(person_id, group_id, desde, hasta, primary_flag);
            INSERT INTO scout_leader_training_level
                (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at,
                 withdrawal_reason, withdrawn_by_user_id, withdrawn_at)
            VALUES
                (801, 952, 'MANUAL_REGISTRATION', '2023-03-01', 908, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                (801, 953, 'MANUAL_REGISTRATION', '2024-03-01', 908, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (802, 952, 'MANUAL_REGISTRATION', '2023-03-01', 908, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                (802, 953, 'MANUAL_REGISTRATION', '2024-03-01', 908, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (803, 952, 'MANUAL_REGISTRATION', '2023-03-01', 908, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                (803, 953, 'MANUAL_REGISTRATION', '2024-03-01', 908, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (804, 952, 'MANUAL_REGISTRATION', '2023-03-01', 908, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                (804, 953, 'MANUAL_REGISTRATION', '2024-03-01', 908, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (805, 952, 'MANUAL_REGISTRATION', '2023-03-01', 908, '2023-03-01T12:00:00Z', NULL, NULL, NULL),
                (806, 953, 'MANUAL_REGISTRATION', '2024-03-01', 908, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (807, 953, 'MANUAL_REGISTRATION', '2024-03-01', 908, '2024-03-01T12:00:00Z', NULL, NULL, NULL),
                (807, 952, 'MANUAL_REGISTRATION', '2023-03-01', 908, '2023-03-01T12:00:00Z', 'Error', 908, '2025-01-01T12:00:00Z');
            """
        );
}
