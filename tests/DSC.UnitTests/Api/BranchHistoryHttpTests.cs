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

[Collection("Training requirements PostgreSQL")]
public class BranchHistoryHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const string HistoryPath = "/api/v1/me/branch-history";

    // 02:00 UTC del 15 de junio = 22:00 del 14 de junio en Bolivia: "hoy" es el 14.
    private static readonly DateTimeOffset Now = new(2026, 6, 15, 2, 0, 0, TimeSpan.Zero);

    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );
    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;
    private long ana;
    private long beto;
    private long groupId;
    private short leaderPositionId;

    private sealed record BranchItem(string Code, string Name);

    private sealed record RecordItem(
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

    private sealed record HistoryItem(BranchItem? CurrentBranch, RecordItem[] Records);

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    public async Task InitializeAsync()
    {
        db = await postgres.CreateDatabase(seed: false);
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
        client.Dispose();
        await app.DisposeAsync();
        await db.DisposeAsync();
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

    private Task<long> ScalarAsync(string sql) => db.Database.SqlQueryRaw<long>(sql).SingleAsync();

    private void Authenticate(long? personId)
    {
        var claims = new List<Claim> { new("roles", "SCOUT_LEADER"), new("sub", "1") };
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

    private object Write(
        string branchCode = "SCOUTS",
        string startDate = "2020-03-01",
        string? endDate = null,
        bool isPrimary = true
    ) =>
        new
        {
            scoutGroupId = groupId,
            branchCode,
            positionId = leaderPositionId,
            startDate,
            endDate,
            isPrimary,
        };

    private async Task<RecordItem> CreateAsync(object payload)
    {
        using var response = await client.PostAsJsonAsync(HistoryPath, payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RecordItem>())!;
    }

    private static async Task AssertProblemAsync(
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

    [Fact]
    public async Task WithoutToken_Gets401()
    {
        using var response = await client.GetAsync(HistoryPath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SessionWithoutPerson_Gets403()
    {
        Authenticate(personId: null);

        using var response = await client.GetAsync(HistoryPath);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    [Fact]
    public async Task NewLeader_HasEmptyHistoryAndNoCurrentBranch()
    {
        Authenticate(ana);

        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);

        Assert.Null(history!.CurrentBranch);
        Assert.Empty(history.Records);
    }

    [Fact]
    public async Task Create_Returns201WithTheRecordAndItBecomesTheCurrentBranch()
    {
        Authenticate(ana);

        using var response = await client.PostAsJsonAsync(HistoryPath, Write());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<RecordItem>())!;
        Assert.True(created.Id > 0);
        Assert.Equal(
            new RecordItem(
                created.Id,
                groupId,
                "Tunari",
                "SCOUTS",
                "Exploradores",
                leaderPositionId,
                "Responsable de unidad",
                "2020-03-01",
                null,
                true,
                true
            ),
            created
        );
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal(new BranchItem("SCOUTS", "Exploradores"), history!.CurrentBranch);
        Assert.Equal([created.Id], history.Records.Select(r => r.Id));
    }

    [Fact]
    public async Task History_ListsCurrentRecordsFirstThenByStartDateDescending()
    {
        Authenticate(ana);
        var oldest = await CreateAsync(Write("CUBS", "2015-01-01", "2016-12-31"));
        var current = await CreateAsync(Write("ROVERS", "2010-01-01", null, isPrimary: false));
        var newest = await CreateAsync(Write("SCOUTS", "2018-01-01", "2019-12-31"));

        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);

        Assert.Equal([current.Id, newest.Id, oldest.Id], history!.Records.Select(r => r.Id));
        Assert.Null(history.CurrentBranch);
    }

    [Fact]
    public async Task History_OnlyShowsTheAuthenticatedLeadersRecords()
    {
        Authenticate(beto);
        await CreateAsync(Write());
        Authenticate(ana);

        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);

        Assert.Empty(history!.Records);
    }

    [Theory]
    [InlineData("2020-03-01", "2020-02-28")]
    [InlineData("2026-06-15", null)]
    [InlineData("2020-03-01", "2026-06-15")]
    public async Task Create_WithEndBeforeStartOrFutureDates_Gets400InvalidDates(
        string startDate,
        string? endDate
    )
    {
        Authenticate(ana);

        using var response = await client.PostAsJsonAsync(
            HistoryPath,
            Write(startDate: startDate, endDate: endDate)
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:branch-history:invalid-dates"
        );
    }

    [Fact]
    public async Task Create_StartingTodayInBolivia_IsAccepted()
    {
        Authenticate(ana);

        var created = await CreateAsync(Write(startDate: "2026-06-14", endDate: "2026-06-14"));

        Assert.Equal("2026-06-14", created.EndDate);
        Assert.False(created.IsCurrent);
    }

    [Fact]
    public async Task Create_SecondCurrentPrimary_Gets409()
    {
        Authenticate(ana);
        await CreateAsync(Write("SCOUTS"));

        using var response = await client.PostAsJsonAsync(HistoryPath, Write("ROVERS"));

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:branch-history:current-primary-exists"
        );
    }

    [Fact]
    public async Task Create_CurrentNonPrimaryAlongsideThePrimary_IsAccepted()
    {
        Authenticate(ana);
        await CreateAsync(Write("SCOUTS"));

        var support = await CreateAsync(Write("ROVERS", isPrimary: false));

        Assert.True(support.IsCurrent);
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal("SCOUTS", history!.CurrentBranch!.Code);
    }

    public static TheoryData<string> InvalidPayloads =>
        new()
        {
            """{"branchCode":"SCOUTS","positionId":1,"startDate":"2020-01-01","isPrimary":true}""",
            """{"scoutGroupId":1,"branchCode":"BEAVERS","positionId":1,"startDate":"2020-01-01","isPrimary":true}""",
            """{"scoutGroupId":999999,"branchCode":"SCOUTS","positionId":1,"startDate":"2020-01-01","isPrimary":true}""",
            """{"scoutGroupId":1,"branchCode":"SCOUTS","positionId":9999,"startDate":"2020-01-01","isPrimary":true}""",
            """{"scoutGroupId":1,"branchCode":"SCOUTS","positionId":1,"isPrimary":true}""",
        };

    [Theory]
    [MemberData(nameof(InvalidPayloads))]
    public async Task Create_WithMissingOrUnknownFields_Gets400(string template)
    {
        Authenticate(ana);
        var json = template
            .Replace("\"scoutGroupId\":1,", $"\"scoutGroupId\":{groupId},")
            .Replace("\"positionId\":1,", $"\"positionId\":{leaderPositionId},");

        using var response = await client.PostAsync(
            HistoryPath,
            new StringContent(json, Encoding.UTF8, "application/json")
        );

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, type: null);
    }

    [Fact]
    public async Task Update_CorrectsAnOwnRecord()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write("SCOUTS", "2020-03-01"));

        using var response = await client.PutAsJsonAsync(
            $"{HistoryPath}/{record.Id}",
            Write("VENTURERS", "2019-02-01", "2021-12-31")
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<RecordItem>())!;
        Assert.Equal(
            record with
            {
                BranchCode = "VENTURERS",
                BranchName = "Pioneros",
                StartDate = "2019-02-01",
                EndDate = "2021-12-31",
                IsCurrent = false,
            },
            updated
        );
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Null(history!.CurrentBranch);
        Assert.Equal([updated], history.Records);
    }

    [Fact]
    public async Task Update_KeepingTheOnlyCurrentPrimary_IsAccepted()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write("SCOUTS"));

        using var response = await client.PutAsJsonAsync(
            $"{HistoryPath}/{record.Id}",
            Write("ROVERS")
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Update_TurningARecordIntoASecondCurrentPrimary_Gets409()
    {
        Authenticate(ana);
        await CreateAsync(Write("SCOUTS"));
        var closed = await CreateAsync(Write("CUBS", "2015-01-01", "2016-12-31"));

        using var response = await client.PutAsJsonAsync(
            $"{HistoryPath}/{closed.Id}",
            Write("CUBS", "2015-01-01", null)
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:branch-history:current-primary-exists"
        );
    }

    [Fact]
    public async Task Update_WithEndBeforeStart_Gets400InvalidDates()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write());

        using var response = await client.PutAsJsonAsync(
            $"{HistoryPath}/{record.Id}",
            Write(startDate: "2020-03-01", endDate: "2020-01-01")
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:branch-history:invalid-dates"
        );
    }

    [Fact]
    public async Task Close_EndsTheCurrentRecordAndClearsTheCurrentBranch()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write());

        using var response = await client.PostAsJsonAsync(
            $"{HistoryPath}/{record.Id}/close",
            new { endDate = "2026-06-14" }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var closed = (await response.Content.ReadFromJsonAsync<RecordItem>())!;
        Assert.Equal(record with { EndDate = "2026-06-14", IsCurrent = false }, closed);
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Null(history!.CurrentBranch);
    }

    [Fact]
    public async Task ChangingBranch_IsClosingTheCurrentAndCreatingANewPrimary()
    {
        Authenticate(ana);
        var scouts = await CreateAsync(Write("SCOUTS", "2020-03-01"));
        using var close = await client.PostAsJsonAsync(
            $"{HistoryPath}/{scouts.Id}/close",
            new { endDate = "2024-01-31" }
        );
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);

        var rovers = await CreateAsync(Write("ROVERS", "2024-02-01"));

        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal(new BranchItem("ROVERS", "Rovers"), history!.CurrentBranch);
        Assert.Equal([rovers.Id, scouts.Id], history.Records.Select(r => r.Id));
    }

    [Theory]
    [InlineData("2020-02-28")]
    [InlineData("2026-06-15")]
    public async Task Close_WithEndBeforeStartOrInTheFuture_Gets400InvalidDates(string endDate)
    {
        Authenticate(ana);
        var record = await CreateAsync(Write(startDate: "2020-03-01"));

        using var response = await client.PostAsJsonAsync(
            $"{HistoryPath}/{record.Id}/close",
            new { endDate }
        );

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:branch-history:invalid-dates"
        );
    }

    [Fact]
    public async Task Close_WithoutEndDate_Gets400()
    {
        Authenticate(ana);
        var record = await CreateAsync(Write());

        using var response = await client.PostAsJsonAsync(
            $"{HistoryPath}/{record.Id}/close",
            new { }
        );

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, type: null);
    }

    [Fact]
    public async Task AnotherLeadersRecord_CannotBeEditedNorClosed_403AndUnchanged()
    {
        Authenticate(beto);
        var betosRecord = await CreateAsync(Write("SCOUTS"));
        Authenticate(ana);

        using var put = await client.PutAsJsonAsync(
            $"{HistoryPath}/{betosRecord.Id}",
            Write("ROVERS")
        );
        using var close = await client.PostAsJsonAsync(
            $"{HistoryPath}/{betosRecord.Id}/close",
            new { endDate = "2026-06-14" }
        );

        await AssertProblemAsync(put, HttpStatusCode.Forbidden, "urn:dsc:authorization:forbidden");
        await AssertProblemAsync(
            close,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
        Authenticate(beto);
        var history = await client.GetFromJsonAsync<HistoryItem>(HistoryPath);
        Assert.Equal([betosRecord], history!.Records);
    }

    [Fact]
    public async Task UnknownRecord_Gets404()
    {
        Authenticate(ana);

        using var put = await client.PutAsJsonAsync($"{HistoryPath}/999999", Write());
        using var close = await client.PostAsJsonAsync(
            $"{HistoryPath}/999999/close",
            new { endDate = "2026-06-14" }
        );

        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, close.StatusCode);
    }
}
