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
using DSC.Application.Files;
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
/// Registro manual de un nivel de formación ya obtenido. Seams: <c>POST /api/v1/files</c>,
/// <c>POST</c> y <c>GET /api/v1/leaders/{personId}/training-levels</c>, y <c>GET /api/v1/files/{id}</c>.
/// "Hoy" en Bolivia es el 4 de diciembre de 2026, aunque en UTC ya es 5. Ana no tiene niveles vigentes:
/// IM III se le retiró. Diego tiene IM I-II.
/// </summary>
[Collection("Training requirements PostgreSQL 6")]
public sealed class TrainingLevelRegistrationHttpTests(RequirementsPostgres postgres)
    : IAsyncLifetime
{
    private const string CertificatePurpose = "TRAINING_LEVEL_CERTIFICATE";
    private const string OtherPurpose = "TEST_OTHER";
    private static readonly byte[] PdfBytes = "%PDF-1.7\ncertificado"u8.ToArray();
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 2, 20, 0, TimeSpan.Zero);
    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );

    private static readonly Actor Rita = new(806, 708, "DISTRICT_TRAINING_MANAGER");
    private static readonly Actor Raul = new(807, 709, "DISTRICT_TRAINING_MANAGER");
    private static readonly Actor Sara = new(803, 703, "DISTRICT_SECRETARY");
    private static readonly Actor Carla = new(804, 704, "ADULT_RESOURCES_COORDINATOR");
    private static readonly Actor Ana = new(805, 705, "SCOUT_LEADER");
    private static readonly Actor Diego = new(801, 701, "SCOUT_LEADER");

    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "dsc-training-levels-" + Guid.NewGuid().ToString("N")
    );
    private RequirementsPostgres.DatabaseLease dbLease = null!;
    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;

    private sealed record Actor(long UserId, long PersonId, string Role);

    private sealed record PersonRef(long PersonId, string FullName);

    private sealed record Withdrawal(string Reason);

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

    private sealed record HistoryLevel(
        string LevelCode,
        DateTimeOffset GrantedAt,
        string Origin,
        PersonRef GrantedBy
    );

    private sealed record History(HistoryLevel[] Levels);

    private sealed record Advisor(long PersonId);

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private static string LevelsPath(long personId) =>
        $"/api/v1/leaders/{personId}/training-levels";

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
        builder.Configuration["FileStorage:RootPath"] = root;
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(FilesController).Assembly);
        builder.Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(db.Database.GetConnectionString()!);
        builder.Services.AddApi();
        builder.Services.AddFilePurpose(new FilePurpose(OtherPurpose, [FileTypes.Pdf]));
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
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private Task SeedAsync() =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO training_line (code, name) VALUES ('PJ', 'Programa de Jóvenes'), ('AE', 'Adultos en el Escultismo')
                ON CONFLICT (code) DO NOTHING;
            INSERT INTO training_level (id, code, name, training_line_id, is_active)
                SELECT l.id, l.code, l.name, line.id, l.active FROM training_line line,
                    (VALUES (951, 'IM I-II', 'Insignia de Madera I-II', 'PJ', true),
                            (952, 'IM III', 'Insignia de Madera III', 'PJ', true),
                            (953, 'ASESOR_PERSONAL_FORMACION', 'Asesor Personal de Formación', 'AE', true),
                            (954, 'ANTIGUO', 'Nivel antiguo', 'PJ', false)) AS l(id, code, name, line_code, active)
                WHERE line.code = l.line_code;
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT p.id, p.ci, p.nombre, p.apellido, s.id FROM person_status s,
                    (VALUES (701, '9100701', 'Diego', 'Flores'),
                            (703, '9100703', 'Sara', 'Vidal'),
                            (704, '9100704', 'Carla', 'Mendez'),
                            (705, '9100705', 'Ana', 'Quispe'),
                            (708, '9100708', 'Rita', 'Paz'),
                            (709, '9100709', 'Raúl', 'Soto')) AS p(id, ci, nombre, apellido)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible) VALUES (701, false), (705, false);
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT u.id, u.person_id, u.username, u.username || '@example.test', 'hash', s.id FROM user_status s,
                    (VALUES (801, 701, 'diego'), (803, 703, 'sara'), (804, 704, 'carla'),
                            (805, 705, 'ana'), (806, 708, 'rita'), (807, 709, 'raul')) AS u(id, person_id, username)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader_training_level
                (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at,
                 withdrawal_reason, withdrawn_by_user_id, withdrawn_at)
            VALUES
                (705, 952, 'MANUAL_REGISTRATION', '2026-10-01', 806, '2026-10-01T12:00:00Z',
                    'Otorgado por error', 806, '2026-11-02T15:00:00Z'),
                (701, 951, 'LEVEL_CONFIRMATION', '2024-05-01', 806, '2024-05-01T12:00:00Z', NULL, NULL, NULL);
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

    private async Task<long> UploadAsync(Actor uploader, string purpose = CertificatePurpose)
    {
        Authenticate(uploader);
        var file = new ByteArrayContent(PdfBytes);
        file.Headers.ContentType = MediaTypeHeaderValue.Parse("application/pdf");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(purpose), "purpose" },
            { file, "file", "certificado.pdf" },
        };
        using var response = await client.PostAsync("/api/v1/files", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetInt64();
    }

    private Task<HttpResponseMessage> RegisterAsync(
        long personId,
        string? levelCode = "IM III",
        string? grantedOn = "2025-08-10",
        long? certificateFileId = null
    ) =>
        client.PostAsJsonAsync(
            LevelsPath(personId),
            new
            {
                levelCode,
                grantedOn,
                certificateFileId,
            }
        );

    private async Task<Level> RegisteredAsync(
        long personId,
        string levelCode = "IM III",
        string grantedOn = "2025-08-10",
        long? certificateFileId = null
    )
    {
        using var response = await RegisterAsync(personId, levelCode, grantedOn, certificateFileId);
        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        return (await response.Content.ReadFromJsonAsync<Level>())!;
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

    private async Task<HttpStatusCode> DownloadStatusAsync(Actor actor, long fileId)
    {
        Authenticate(actor);
        using var response = await client.GetAsync($"/api/v1/files/{fileId}");
        return response.StatusCode;
    }

    [Fact]
    public async Task RegisteredLevelAppearsWithManualOriginAuthorAndInstant()
    {
        var certificate = await UploadAsync(Rita);

        using var response = await RegisterAsync(Ana.PersonId, certificateFileId: certificate);

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        Assert.Equal(LevelsPath(Ana.PersonId), response.Headers.Location!.OriginalString);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var created = (await response.Content.ReadFromJsonAsync<Level>())!;
        Assert.True(created.Id > 0);
        Assert.Equal(
            new Level(
                created.Id,
                "IM III",
                "Insignia de Madera III",
                "PJ",
                "2025-08-10",
                Now,
                "MANUAL_REGISTRATION",
                new PersonRef(Rita.PersonId, "Rita Paz"),
                certificate,
                Current: true,
                Withdrawal: null
            ),
            created
        );
        var history = await client.GetFromJsonAsync<History>(
            $"/api/v1/leaders/{Ana.PersonId}/training-history"
        );
        Assert.Equal(
            new HistoryLevel("IM III", Now, "MANUAL_REGISTRATION", new(Rita.PersonId, "Rita Paz")),
            Assert.Single(history!.Levels)
        );
    }

    [Fact]
    public async Task RegisteringAgainAfterAWithdrawalKeepsThePreviousOne()
    {
        Authenticate(Carla);

        var created = await RegisteredAsync(Ana.PersonId);

        Assert.Null(created.CertificateFileId);
        var levels = (await client.GetFromJsonAsync<Level[]>(LevelsPath(Ana.PersonId)))!;
        Assert.Equal(2, levels.Length);
        Assert.Equal(created, levels[0]);
        Assert.NotEqual(created.Id, levels[1].Id);
        Assert.False(levels[1].Current);
        Assert.Equal("Otorgado por error", levels[1].Withdrawal!.Reason);
    }

    [Fact]
    public async Task LeaderWithBothLevelsRegisteredBecomesAnEligibleTrainingAdvisor()
    {
        Authenticate(Rita);
        await RegisteredAsync(Ana.PersonId);
        await RegisteredAsync(Ana.PersonId, "ASESOR_PERSONAL_FORMACION");

        Authenticate(Diego);
        var advisors = await client.GetFromJsonAsync<Advisor[]>("/api/v1/training-advisors");

        Assert.Equal(new Advisor(Ana.PersonId), Assert.Single(advisors!));
    }

    [Fact]
    public async Task ACurrentLevelCannotBeRegisteredAgain()
    {
        Authenticate(Rita);

        using var response = await RegisterAsync(Diego.PersonId, "IM I-II");

        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:training-level:already-granted"
        );
        Assert.Single((await client.GetFromJsonAsync<Level[]>(LevelsPath(Diego.PersonId)))!);
    }

    [Fact]
    public async Task GrantDateCannotBeInTheFutureInBolivia()
    {
        Authenticate(Rita);

        using var tomorrow = await RegisterAsync(Ana.PersonId, grantedOn: "2026-12-05");
        await AssertProblemAsync(
            tomorrow,
            HttpStatusCode.BadRequest,
            "urn:dsc:training-level:granted-on-in-future"
        );

        var today = await RegisteredAsync(Ana.PersonId, grantedOn: "2026-12-04");
        Assert.Equal("2026-12-04", today.GrantedOn);
    }

    [Theory]
    [InlineData("NO_EXISTE")]
    [InlineData("ANTIGUO")]
    public async Task UnknownOrInactiveLevelIsRejected(string levelCode)
    {
        Authenticate(Rita);

        using var response = await RegisterAsync(Ana.PersonId, levelCode);

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:training-level:level-not-found"
        );
    }

    [Theory]
    [InlineData(null, "2025-08-10")]
    [InlineData("IM III", null)]
    public async Task LevelAndGrantDateAreRequired(string? levelCode, string? grantedOn)
    {
        Authenticate(Rita);

        using var response = await RegisterAsync(Ana.PersonId, levelCode, grantedOn);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task OtherRolesAreForbiddenWithoutRevealingTheLeaderOrTheRequest()
    {
        foreach (var actor in new[] { Sara, Ana })
        {
            Authenticate(actor);
            foreach (var personId in new[] { Ana.PersonId, 123_456 })
            {
                using var response = await RegisterAsync(personId, levelCode: null, "2030-01-01");
                await AssertProblemAsync(
                    response,
                    HttpStatusCode.Forbidden,
                    "urn:dsc:authorization:forbidden"
                );
            }
        }
    }

    [Theory]
    [InlineData("{ no es JSON")]
    [InlineData(null)]
    public async Task OtherRolesAreForbiddenEvenWithAnUnreadableOrMissingBody(string? body)
    {
        Authenticate(Ana);
        using var content = body is null
            ? null
            : new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(LevelsPath(Ana.PersonId), content);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    [Fact]
    public async Task AnonymousIsUnauthorized()
    {
        using var response = await RegisterAsync(Ana.PersonId);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task UnknownLeaderReturns404()
    {
        Authenticate(Rita);

        foreach (var personId in new[] { Sara.PersonId, 123_456 })
        {
            using var response = await RegisterAsync(personId);
            await AssertProblemAsync(
                response,
                HttpStatusCode.NotFound,
                "urn:dsc:training-history:leader-not-found"
            );
        }
    }

    [Fact]
    public async Task CertificateMustBeAnExistingLevelCertificateUploadedByTheRegistrar()
    {
        var foreign = await UploadAsync(Raul);
        var otherPurpose = await UploadAsync(Rita, OtherPurpose);

        foreach (var fileId in new[] { foreign, otherPurpose, 999_999 })
        {
            using var response = await RegisterAsync(Ana.PersonId, certificateFileId: fileId);
            await AssertProblemAsync(
                response,
                HttpStatusCode.BadRequest,
                "urn:dsc:training-level:invalid-certificate"
            );
        }
    }

    [Fact]
    public async Task CertificateCannotBackASecondLevel()
    {
        var certificate = await UploadAsync(Rita);
        await RegisteredAsync(Ana.PersonId, certificateFileId: certificate);

        using var second = await RegisterAsync(Diego.PersonId, certificateFileId: certificate);

        await AssertProblemAsync(
            second,
            HttpStatusCode.Conflict,
            "urn:dsc:training-level:certificate-already-used"
        );
    }

    [Fact]
    public async Task LinkedCertificateIsReadableByTheLeaderAndHistoryReadersOnly()
    {
        var certificate = await UploadAsync(Rita);
        await RegisteredAsync(Ana.PersonId, certificateFileId: certificate);

        foreach (var reader in new[] { Ana, Sara, Carla, Raul })
            Assert.Equal(HttpStatusCode.OK, await DownloadStatusAsync(reader, certificate));
        Assert.Equal(HttpStatusCode.Forbidden, await DownloadStatusAsync(Diego, certificate));
    }

    [Fact]
    public async Task UnlinkedCertificateIsReadableOnlyByItsUploader()
    {
        var certificate = await UploadAsync(Rita);

        Assert.Equal(HttpStatusCode.OK, await DownloadStatusAsync(Rita, certificate));
        Assert.Equal(HttpStatusCode.Forbidden, await DownloadStatusAsync(Raul, certificate));
        Assert.Equal(HttpStatusCode.Forbidden, await DownloadStatusAsync(Ana, certificate));
    }

    [Theory]
    [InlineData("image/png", HttpStatusCode.Created)]
    [InlineData("text/plain", HttpStatusCode.BadRequest)]
    public async Task CertificateAcceptsImagesButNotOtherTypes(
        string contentType,
        HttpStatusCode expected
    )
    {
        Authenticate(Rita);
        var isImage = contentType == "image/png";
        byte[] bytes = isImage
            ? [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]
            : "texto"u8.ToArray();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        using var form = new MultipartFormDataContent
        {
            { new StringContent(CertificatePurpose), "purpose" },
            { file, "file", isImage ? "certificado.png" : "certificado.txt" },
        };

        using var response = await client.PostAsync("/api/v1/files", form);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task RegistrationWaitsForAConcurrentGrantOfTheSameLevelAndIsRejected()
    {
        Authenticate(Rita);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await InsertLevelAsync(Ana.PersonId, certificateFileId: null);

        var registration = RegisterAsync(Ana.PersonId);
        await db.AssertBlockedByAsync(db);
        await transaction.CommitAsync();

        using var response = await registration;
        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:training-level:already-granted"
        );
    }

    [Fact]
    public async Task RegistrationRacingForTheSameCertificateIsRejected()
    {
        var certificate = await UploadAsync(Rita);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await InsertLevelAsync(Diego.PersonId, certificate);

        var registration = RegisterAsync(Ana.PersonId, certificateFileId: certificate);
        await db.AssertBlockedByAsync(db);
        await transaction.CommitAsync();

        using var response = await registration;
        await AssertProblemAsync(
            response,
            HttpStatusCode.Conflict,
            "urn:dsc:training-level:certificate-already-used"
        );
    }

    [Fact]
    public async Task SimultaneousRegistrationsGrantTheLevelOnce()
    {
        Authenticate(Rita);

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(_ => RegisterAsync(Ana.PersonId))
        );

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        foreach (var response in responses)
            response.Dispose();
        var levels = (await client.GetFromJsonAsync<Level[]>(LevelsPath(Ana.PersonId)))!;
        Assert.Single(levels, l => l.Current);
    }

    private Task InsertLevelAsync(long personId, long? certificateFileId) =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO scout_leader_training_level
                (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at, certificate_file_id)
            SELECT {personId}, id, 'MANUAL_REGISTRATION', '2025-08-10', {Rita.UserId}, now(), {certificateFileId}::bigint
                FROM training_level WHERE code = 'IM III'
            """
        );
}
