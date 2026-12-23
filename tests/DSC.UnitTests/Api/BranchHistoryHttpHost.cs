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

/// <summary>Host HTTP real con PostgreSQL efímero para "mi historial": Ana y Beto, un grupo y dos cargos.</summary>
public abstract class BranchHistoryHttpHost(RequirementsPostgres postgres) : IAsyncLifetime
{
    protected const string HistoryPath = "/api/v1/me/branch-history";

    // 02:00 UTC del 15 de junio = 22:00 del 14 de junio en Bolivia: "hoy" es el 14.
    protected DateTimeOffset now = new(2026, 6, 15, 2, 0, 0, TimeSpan.Zero);

    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );
    private RequirementsPostgres.DatabaseLease dbLease = null!;
    protected ScoutDbContext db = null!;
    protected WebApplication app = null!;
    protected HttpClient client = null!;
    protected long ana;
    protected long beto;
    protected long groupId;
    protected short leaderPositionId;

    protected sealed record BranchItem(string Code, string Name);

    protected sealed record RecordItem(
        long Id,
        long ScoutGroupId,
        string ScoutGroupName,
        string BranchCode,
        string BranchName,
        short PositionId,
        string PositionName,
        string StartDate,
        string? EndDate,
        bool IsPrimary,
        bool IsCurrent
    );

    protected sealed record HistoryItem(BranchItem? CurrentBranch, RecordItem[] Records);

    private sealed class HostClock(BranchHistoryHttpHost host) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => host.now;
    }

    public virtual async Task InitializeAsync()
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
            .AddApplicationPart(typeof(BranchHistoryController).Assembly);
        builder.Services.AddSingleton<TimeProvider>(new HostClock(this));
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(db.Database.GetConnectionString()!);
        builder.Services.AddApi();
        Configure(builder);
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

    /// <summary>Otra conexión a la misma base, para simular una operación simultánea.</summary>
    protected ScoutDbContext OpenDb() => postgres.Open(db.Database.GetConnectionString()!);

    protected virtual void Configure(WebApplicationBuilder builder) { }

    public virtual async Task DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        await dbLease.DisposeAsync();
    }

    private async Task SeedAsync()
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO scout_group (name) VALUES ('Tunari');
            INSERT INTO scout_position (code, name, description) VALUES
                ('UNIT_LEADER', 'Responsable de unidad', 'Incluye manada, tropa, unidad y clan'),
                ('UNIT_ASSISTANT', 'Asistente de unidad', 'Incluye manada, tropa, unidad y clan');
            INSERT INTO person (id_card, first_name, first_last_name, person_status_id)
                SELECT ci, nombre, 'Ficticia', id FROM person_status,
                    (VALUES ('9100208', 'Ana'), ('9100209', 'Beto')) AS p(ci, nombre)
                WHERE code = 'ACTIVE';
            """
        );
        ana = await ScalarAsync("SELECT id AS \"Value\" FROM person WHERE id_card = '9100208'");
        beto = await ScalarAsync("SELECT id AS \"Value\" FROM person WHERE id_card = '9100209'");
        groupId = await ScalarAsync("SELECT id AS \"Value\" FROM scout_group");
        leaderPositionId = (short)
            await ScalarAsync(
                "SELECT id::bigint AS \"Value\" FROM scout_position WHERE code = 'UNIT_LEADER'"
            );
    }

    protected Task<long> ScalarAsync(string sql) =>
        db.Database.SqlQueryRaw<long>(sql).SingleAsync();

    protected virtual void Authenticate(
        long? personId,
        string role = "SCOUT_LEADER",
        long userId = 1
    )
    {
        var claims = new List<Claim> { new("roles", role), new("sub", userId.ToString()) };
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

    protected object Write(
        string branchCode = "SCOUTS",
        string startDate = "2020-03-01",
        string? endDate = null,
        bool isPrimary = true,
        long? scoutGroupId = null
    ) =>
        new
        {
            scoutGroupId = scoutGroupId ?? groupId,
            branchCode,
            positionId = leaderPositionId,
            startDate,
            endDate,
            isPrimary,
        };

    protected async Task<RecordItem> CreateAsync(object payload)
    {
        using var response = await client.PostAsJsonAsync(HistoryPath, payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RecordItem>())!;
    }

    protected static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string? type
    )
    {
        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal((int)status, json.RootElement.GetProperty("status").GetInt32());
        if (type is not null)
            Assert.Equal(type, json.RootElement.GetProperty("type").GetString());
    }
}
