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
/// Registro manual de un módulo aprobado antes del sistema. Seams: <c>POST /api/v1/files</c>,
/// <c>POST /api/v1/leaders/{personId}/prior-modules</c> y <c>GET /api/v1/files/{id}</c>.
/// "Hoy" en Bolivia es el 5 de diciembre de 2026.
/// </summary>
[Collection("Training requirements PostgreSQL")]
public sealed class PriorModuleRegistrationHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const long Module = 900;
    private const long OtherModule = 901;
    private const string CertificatePurpose = "PRIOR_MODULE_CERTIFICATE";
    private const string OtherPurpose = "TEST_OTHER";
    private static readonly byte[] PdfBytes = "%PDF-1.7\ncertificado"u8.ToArray();
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 14, 20, 0, TimeSpan.Zero);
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
        "dsc-prior-modules-" + Guid.NewGuid().ToString("N")
    );
    private RequirementsPostgres.DatabaseLease dbLease = null!;
    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;

    private sealed record Actor(long UserId, long PersonId, string Role);

    private sealed record PersonRef(long PersonId, string FullName);

    private sealed record PriorModule(
        long Id,
        long PersonId,
        long ModuleId,
        string ApprovalDate,
        string Origin,
        PersonRef RegisteredBy,
        DateTimeOffset RegisteredAt,
        long CertificateFileId
    );

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private static string PriorModulesPath(long personId) =>
        $"/api/v1/leaders/{personId}/prior-modules";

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
            INSERT INTO training_module (id, name) VALUES (900, 'Módulo 3 - Programa de jóvenes'), (901, 'Módulo 4 - Gestión');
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
        long? certificateFileId,
        string approvalDate = "2023-02-01",
        long moduleId = Module
    ) =>
        client.PostAsJsonAsync(
            PriorModulesPath(personId),
            new
            {
                moduleId,
                approvalDate,
                certificateFileId,
                notes = "Curso 2023 en La Paz",
            }
        );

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
    public async Task TrainingManagerRegistersPriorModuleWithCertificateDateAndAuthor()
    {
        var certificate = await UploadAsync(Rita);

        using var response = await RegisterAsync(Ana.PersonId, certificate);

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        Assert.Equal(
            $"/api/v1/leaders/{Ana.PersonId}/training-history",
            response.Headers.Location!.OriginalString
        );
        Assert.True(response.Headers.CacheControl!.NoStore);
        var created = (await response.Content.ReadFromJsonAsync<PriorModule>())!;
        Assert.True(created.Id > 0);
        Assert.Equal(Ana.PersonId, created.PersonId);
        Assert.Equal(Module, created.ModuleId);
        Assert.Equal("2023-02-01", created.ApprovalDate);
        Assert.Equal("MANUAL_REGISTRATION", created.Origin);
        Assert.Equal(new PersonRef(Rita.PersonId, "Rita Paz"), created.RegisteredBy);
        Assert.Equal(Now, created.RegisteredAt);
        Assert.Equal(certificate, created.CertificateFileId);
    }

    [Fact]
    public async Task RegistrationWithoutCertificateIsRejected()
    {
        Authenticate(Rita);

        using var response = await RegisterAsync(Ana.PersonId, certificateFileId: null);

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:training-history:certificate-required"
        );
    }

    [Theory]
    [InlineData("DISTRICT_SECRETARY")]
    [InlineData("ADULT_RESOURCES_COORDINATOR")]
    [InlineData("SCOUT_LEADER")]
    public async Task OtherRolesCannotRegister(string role)
    {
        var certificate = await UploadAsync(Rita);
        var actor = role switch
        {
            "DISTRICT_SECRETARY" => Sara,
            "ADULT_RESOURCES_COORDINATOR" => Carla,
            _ => Ana,
        };
        Authenticate(actor);

        using var response = await RegisterAsync(Ana.PersonId, certificate);

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    [Fact]
    public async Task CertificateMustBeAnExistingPriorModuleCertificateUploadedByTheRegistrar()
    {
        var foreign = await UploadAsync(Sara);
        var otherPurpose = await UploadAsync(Rita, OtherPurpose);
        Authenticate(Rita);

        foreach (var fileId in new[] { foreign, otherPurpose, 999_999 })
        {
            using var response = await RegisterAsync(Ana.PersonId, fileId);
            await AssertProblemAsync(
                response,
                HttpStatusCode.BadRequest,
                "urn:dsc:training-history:invalid-certificate"
            );
        }
    }

    [Fact]
    public async Task CertificateCannotBeReusedForAnotherRecord()
    {
        var certificate = await UploadAsync(Rita);
        using var first = await RegisterAsync(Ana.PersonId, certificate);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var second = await RegisterAsync(Diego.PersonId, certificate);

        await AssertProblemAsync(
            second,
            HttpStatusCode.Conflict,
            "urn:dsc:training-history:certificate-already-used"
        );
    }

    [Fact]
    public async Task ApprovalDateCannotBeInTheFutureInBolivia()
    {
        var certificate = await UploadAsync(Rita);

        using var tomorrow = await RegisterAsync(Ana.PersonId, certificate, "2026-12-06");
        await AssertProblemAsync(
            tomorrow,
            HttpStatusCode.BadRequest,
            "urn:dsc:training-history:approval-date-in-future"
        );

        using var today = await RegisterAsync(Ana.PersonId, certificate, "2026-12-05");
        Assert.Equal(HttpStatusCode.Created, today.StatusCode);
    }

    [Fact]
    public async Task UnknownModuleIsRejected()
    {
        var certificate = await UploadAsync(Rita);

        using var response = await RegisterAsync(Ana.PersonId, certificate, moduleId: 123_456);

        await AssertProblemAsync(
            response,
            HttpStatusCode.BadRequest,
            "urn:dsc:training-history:module-not-found"
        );
    }

    [Fact]
    public async Task UnknownLeaderReturns404()
    {
        var certificate = await UploadAsync(Rita);

        using var notALeader = await RegisterAsync(Sara.PersonId, certificate);
        await AssertProblemAsync(
            notALeader,
            HttpStatusCode.NotFound,
            "urn:dsc:training-history:leader-not-found"
        );

        using var missing = await RegisterAsync(123_456, certificate);
        await AssertProblemAsync(
            missing,
            HttpStatusCode.NotFound,
            "urn:dsc:training-history:leader-not-found"
        );
    }

    [Fact]
    public async Task SameModuleAndDateCannotBeRegisteredTwiceForTheLeader()
    {
        var first = await UploadAsync(Rita);
        var second = await UploadAsync(Rita);
        var third = await UploadAsync(Rita);
        using var created = await RegisterAsync(Ana.PersonId, first);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var duplicate = await RegisterAsync(Ana.PersonId, second);
        await AssertProblemAsync(
            duplicate,
            HttpStatusCode.Conflict,
            "urn:dsc:training-history:duplicate-prior-module"
        );

        using var otherDate = await RegisterAsync(Ana.PersonId, third, "2023-03-01");
        Assert.Equal(HttpStatusCode.Created, otherDate.StatusCode);
    }

    [Fact]
    public async Task LinkedCertificateIsReadableByTheLeaderAndHistoryReadersOnly()
    {
        var certificate = await UploadAsync(Rita);
        using var created = await RegisterAsync(Ana.PersonId, certificate);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        Assert.Equal(HttpStatusCode.OK, await DownloadStatusAsync(Ana, certificate));
        Assert.Equal(HttpStatusCode.OK, await DownloadStatusAsync(Sara, certificate));
        Assert.Equal(HttpStatusCode.OK, await DownloadStatusAsync(Carla, certificate));
        Assert.Equal(HttpStatusCode.OK, await DownloadStatusAsync(Raul, certificate));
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
}
