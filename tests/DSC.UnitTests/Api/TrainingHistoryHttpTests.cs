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
/// Seams: <c>GET /api/v1/me/training-history</c> y <c>GET /api/v1/leaders/{personId}/training-history</c>.
/// Hoy en Bolivia es el 5 de diciembre de 2026. Programación 900 (Introducción al Programa, PJ, obligatorio
/// para PJ_BASIC) con sesiones del 20 y 27 de noviembre: Ana asiste a ambas y Diego falta a la segunda.
/// Ana además aprobó Métodos el 2024-12-04 (más de 2 años) y Ética el 2024-12-05 (exactamente 2 años).
/// Programación 935 (Gestión de grupos, GI) abierta, sin inscritos, con sesiones del 21 y 28 de noviembre y 4 de diciembre.
/// </summary>
[Collection("Training requirements PostgreSQL 6")]
public sealed class TrainingHistoryHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const long AnaPerson = 705;
    private const long DiegoPerson = 701;
    private const long MissingPerson = 799;
    private const long IntroModule = 900;
    private const long GroupsModule = 901;
    private const long MethodsModule = 902;
    private const long EthicsModule = 903;
    private const long FirstSchedule = 931;
    private const long LastSchedule = 932;
    private const long AnaEnrollment = 941;
    private const long DiegoEnrollment = 942;
    private const long GroupsProgramming = 935;
    private const long GroupsFirst = 936;
    private const long GroupsMiddle = 937;
    private const long GroupsLast = 938;
    private const string MePath = "/api/v1/me/training-history";
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 14, 20, 0, TimeSpan.Zero);
    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );
    private static readonly byte[] PdfBytes = "%PDF-1.7\n%test\n"u8.ToArray();

    private static readonly Actor Ana = new(805, AnaPerson, "SCOUT_LEADER");
    private static readonly Actor Diego = new(801, DiegoPerson, "SCOUT_LEADER");
    private static readonly Actor Sara = new(803, 703, "DISTRICT_SECRETARY");
    private static readonly Actor Rita = new(806, 708, "DISTRICT_TRAINING_MANAGER");

    public static TheoryData<string> ReaderRoles =>
        ["DISTRICT_SECRETARY", "DISTRICT_TRAINING_MANAGER", "ADULT_RESOURCES_COORDINATOR"];

    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "dsc-training-history-" + Guid.NewGuid().ToString("N")
    );
    private RequirementsPostgres.DatabaseLease dbLease = null!;
    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;

    private sealed record Actor(long UserId, long PersonId, string Role);

    private sealed record PersonRef(long PersonId, string FullName);

    private sealed record Leader(long PersonId, string FullName, string Ci);

    private sealed record Level(
        string LevelCode,
        string LevelName,
        string LineCode,
        string GrantedOn,
        DateTimeOffset GrantedAt,
        string Origin,
        PersonRef GrantedBy
    );

    private sealed record ModuleEntry(
        long ModuleId,
        string ModuleName,
        string[] LineCodes,
        string Kind,
        string[] MandatoryForLevelCodes,
        bool Approved,
        string? ApprovalDate,
        bool PresentableToday,
        JsonElement[] UsedInLevels,
        string Origin,
        PersonRef? RegisteredBy,
        long? CertificateFileId
    );

    private sealed record TaughtModule(
        long ModuleId,
        string ModuleName,
        int DeliveredSessions,
        string? LastDeliveredOn,
        int PendingSessions,
        string? NextSessionOn
    );

    private sealed record History(
        Leader Leader,
        string AsOf,
        Level[] Levels,
        ModuleEntry[] Modules,
        TaughtModule[] TaughtModules
    );

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private static string LeaderPath(long personId) =>
        $"/api/v1/leaders/{personId}/training-history";

    [Fact]
    public async Task OwnHistoryShowsLeaderCurrentLevelsAndModulesWithNoStore()
    {
        await FinishProgrammingAsync();
        Authenticate(Ana);

        var response = await client.GetAsync(MePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var history = (await response.Content.ReadFromJsonAsync<History>())!;
        Assert.Equal(new Leader(AnaPerson, "Ana Quispe", "9100705"), history.Leader);
        Assert.Equal("2026-12-05", history.AsOf);
        var level = Assert.Single(history.Levels);
        Assert.Equal(
            new Level(
                "PJ_BASIC",
                "Nivel Básico PJ",
                "PJ",
                "2025-08-10",
                new DateTimeOffset(2025, 8, 11, 12, 0, 0, TimeSpan.Zero),
                "MANUAL_REGISTRATION",
                new PersonRef(708, "Rita Paz")
            ),
            level
        );
        Assert.Equal(
            [IntroModule, EthicsModule, MethodsModule],
            history.Modules.Select(m => m.ModuleId)
        );
    }

    [Fact]
    public async Task AttendingEverySessionApprovesWithLastSessionDate()
    {
        await FinishProgrammingAsync();
        Authenticate(Ana);

        var history = await GetAsync(MePath);

        var intro = history.Modules.Single(m => m.ModuleId == IntroModule);
        Assert.Equal("Introducción al Programa", intro.ModuleName);
        Assert.Equal(["PJ"], intro.LineCodes);
        Assert.Equal("MANDATORY", intro.Kind);
        Assert.Equal(["PJ_BASIC"], intro.MandatoryForLevelCodes);
        Assert.True(intro.Approved);
        Assert.Equal("2026-11-27", intro.ApprovalDate);
        Assert.True(intro.PresentableToday);
        Assert.Empty(intro.UsedInLevels);
        Assert.Equal("SYSTEM", intro.Origin);
        Assert.Null(intro.RegisteredBy);
        Assert.Null(intro.CertificateFileId);
    }

    [Fact]
    public async Task ModulesAreIdentifiedByIdAndNameWithoutModuleCode()
    {
        await FinishProgrammingAsync();
        Authenticate(Ana);

        using var response = await client.GetAsync(MePath);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.All(
            json.RootElement.GetProperty("modules").EnumerateArray(),
            module => Assert.False(module.TryGetProperty("moduleCode", out _))
        );
    }

    [Fact]
    public async Task AbsenceLeavesModuleNotApprovedAndNotPresentable()
    {
        await FinishProgrammingAsync();
        Authenticate(Diego);

        var history = await GetAsync(MePath);

        var intro = Assert.Single(history.Modules);
        Assert.Equal(IntroModule, intro.ModuleId);
        Assert.False(intro.Approved);
        Assert.Null(intro.ApprovalDate);
        Assert.False(intro.PresentableToday);
        Assert.Equal("SYSTEM", intro.Origin);
    }

    [Fact]
    public async Task ModuleApprovedMoreThanTwoYearsAgoIsApprovedButNotPresentable()
    {
        Authenticate(Ana);

        var history = await GetAsync(MePath);

        var methods = history.Modules.Single(m => m.ModuleId == MethodsModule);
        Assert.True(methods.Approved);
        Assert.Equal("2024-12-04", methods.ApprovalDate);
        Assert.False(methods.PresentableToday);
        var ethics = history.Modules.Single(m => m.ModuleId == EthicsModule);
        Assert.Equal("2024-12-05", ethics.ApprovalDate);
        Assert.True(ethics.PresentableToday);
        Assert.Equal("VOLUNTARY", ethics.Kind);
        Assert.Empty(ethics.MandatoryForLevelCodes);
    }

    [Fact]
    public async Task PriorModuleShowsManualOriginAndWhoRegisteredIt()
    {
        var certificate = await UploadCertificateAsync();
        Authenticate(Rita);
        using var registered = await client.PostAsJsonAsync(
            $"/api/v1/leaders/{AnaPerson}/prior-modules",
            new
            {
                moduleId = GroupsModule,
                approvalDate = "2025-03-10",
                certificateFileId = certificate,
            }
        );
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        Authenticate(Ana);

        var history = await GetAsync(MePath);

        var groups = Assert.Single(history.Modules, m => m.ModuleId == GroupsModule);
        Assert.Equal("MANUAL_REGISTRATION", groups.Origin);
        Assert.Equal(new PersonRef(708, "Rita Paz"), groups.RegisteredBy);
        Assert.Equal(certificate, groups.CertificateFileId);
        Assert.True(groups.Approved);
        Assert.Equal("2025-03-10", groups.ApprovalDate);
        Assert.Equal(["GI"], groups.LineCodes);
        Assert.Equal("VOLUNTARY", groups.Kind);
        Assert.True(groups.PresentableToday);
    }

    [Fact]
    public async Task EnrollmentAndAttendanceListsOfEverySessionApproveInHistory()
    {
        var enrollment = await EnrollDiegoInGroupsProgrammingAsync();
        await RecordGroupsListsAsync(enrollment, (GroupsFirst, true), (GroupsMiddle, true));
        Authenticate(Diego);
        Assert.DoesNotContain((await GetAsync(MePath)).Modules, m => m.ModuleId == GroupsModule);

        await RecordGroupsListsAsync(enrollment, (GroupsLast, true));

        Authenticate(Diego);
        var groups = Assert.Single(
            (await GetAsync(MePath)).Modules,
            m => m.ModuleId == GroupsModule
        );
        Assert.True(groups.Approved);
        Assert.Equal("2026-12-05", groups.ApprovalDate);
        Assert.True(groups.PresentableToday);
        Assert.Equal("SYSTEM", groups.Origin);
        Authenticate(Rita);
        Assert.Contains(
            (await GetAsync(LeaderPath(DiegoPerson))).Modules,
            m => m.ModuleId == GroupsModule && m.Approved
        );
    }

    [Fact]
    public async Task CorrectionThatRemovesAttendanceRevokesApprovalInHistory()
    {
        var enrollment = await EnrollDiegoInGroupsProgrammingAsync();
        await RecordGroupsListsAsync(
            enrollment,
            (GroupsFirst, true),
            (GroupsMiddle, true),
            (GroupsLast, true)
        );

        await CorrectGroupsAttendanceAsync(enrollment, GroupsMiddle, present: false);

        Authenticate(Diego);
        var revoked = Assert.Single(
            (await GetAsync(MePath)).Modules,
            m => m.ModuleId == GroupsModule
        );
        Assert.False(revoked.Approved);
        Assert.Null(revoked.ApprovalDate);
        Assert.False(revoked.PresentableToday);

        await CorrectGroupsAttendanceAsync(enrollment, GroupsMiddle, present: true);

        Authenticate(Diego);
        var restored = Assert.Single(
            (await GetAsync(MePath)).Modules,
            m => m.ModuleId == GroupsModule
        );
        Assert.True(restored.Approved);
        Assert.Equal("2026-12-05", restored.ApprovalDate);
    }

    [Fact]
    public async Task TaughtModulesSplitDeliveredAndPendingSessionsWithoutCancelledOnes()
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO training_module_instructor (training_module_schedule_id, instructor_type, person_id, invited_at, is_confirmed)
                VALUES (932, 'INTERNAL', 705, now(), false), (936, 'INTERNAL', 705, now(), false),
                       (937, 'INTERNAL', 705, now(), false), (938, 'INTERNAL', 705, now(), false);
            UPDATE training_module_schedule SET status = 'CANCELLED', cancelled_at = now(), cancelled_by_user_id = 803 WHERE id = 932;
            """
        );
        Authenticate(Ana);

        var own = await GetAsync(MePath);

        var expected = new TaughtModule(
            GroupsModule,
            "Gestión de grupos",
            2,
            "2026-11-28",
            1,
            "2026-12-05"
        );
        Assert.Equal(expected, Assert.Single(own.TaughtModules));
        Authenticate(Rita);
        Assert.Equal(
            expected,
            Assert.Single((await GetAsync(LeaderPath(AnaPerson))).TaughtModules)
        );
        Assert.Empty((await GetAsync(LeaderPath(DiegoPerson))).TaughtModules);
    }

    [Theory]
    [InlineData(DiegoPerson)]
    [InlineData(MissingPerson)]
    public async Task AnotherLeaderIsForbiddenWithoutRevealingExistence(long personId)
    {
        Authenticate(Ana);

        var response = await client.GetAsync(LeaderPath(personId));

        await AssertProblemAsync(
            response,
            HttpStatusCode.Forbidden,
            "urn:dsc:authorization:forbidden"
        );
    }

    [Fact]
    public async Task OwnerCanReadOwnHistoryByPersonId()
    {
        Authenticate(Ana);

        var response = await client.GetAsync(LeaderPath(AnaPerson));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Theory]
    [MemberData(nameof(ReaderRoles))]
    public async Task ReaderRolesSeeAnyLeaderHistory(string role)
    {
        await FinishProgrammingAsync();
        Authenticate(new Actor(806, 708, role));

        var response = await client.GetAsync(LeaderPath(AnaPerson));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var history = (await response.Content.ReadFromJsonAsync<History>())!;
        Assert.Equal(AnaPerson, history.Leader.PersonId);
        Assert.Equal(3, history.Modules.Length);
        Assert.Single(history.Levels);
    }

    [Fact]
    public async Task ReaderGetsNotFoundForMissingLeader()
    {
        Authenticate(Rita);

        var response = await client.GetAsync(LeaderPath(MissingPerson));

        await AssertProblemAsync(
            response,
            HttpStatusCode.NotFound,
            "urn:dsc:training-history:leader-not-found"
        );
    }

    [Fact]
    public async Task SessionWithoutLeaderGetsNotFoundForOwnHistory()
    {
        Authenticate(Rita);

        var response = await client.GetAsync(MePath);

        await AssertProblemAsync(
            response,
            HttpStatusCode.NotFound,
            "urn:dsc:training-history:leader-not-found"
        );
    }

    [Fact]
    public async Task AnonymousIsUnauthorized()
    {
        foreach (var path in new[] { MePath, LeaderPath(AnaPerson) })
        {
            var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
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
            INSERT INTO training_line (code, name) VALUES ('PJ', 'Programa de Jóvenes'), ('GI', 'Gestión Institucional')
                ON CONFLICT (code) DO NOTHING;
            INSERT INTO training_level (id, code, name, training_line_id)
                SELECT l.id, l.code, l.name, line.id FROM training_line line,
                    (VALUES (961, 'PJ_BASIC', 'Nivel Básico PJ', 'PJ'),
                            (962, 'GI_BASIC', 'Nivel Básico GI', 'GI')) AS l(id, code, name, line_code)
                WHERE line.code = l.line_code;
            INSERT INTO training_module (id, name)
                VALUES (900, 'Introducción al Programa'), (901, 'Gestión de grupos'), (902, 'Métodos'), (903, 'Ética');
            INSERT INTO training_module_line (training_module_id, training_line_id)
                SELECT m.id, line.id FROM training_line line,
                    (VALUES (900, 'PJ'), (901, 'GI'), (902, 'PJ'), (903, 'GI')) AS m(id, line_code)
                WHERE line.code = m.line_code;
            INSERT INTO training_level_requirement (id, training_level_id, requirement_type, total_modules_count, min_mandatory_modules_count, version)
                VALUES (971, 961, 'MODULES', 4, 2, gen_random_uuid());
            INSERT INTO training_level_mandatory_module (training_level_requirement_id, training_module_id)
                VALUES (971, 900), (971, 902);

            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT p.id, p.ci, p.nombre, p.apellido, s.id FROM person_status s,
                    (VALUES (701, '9100701', 'Diego', 'Flores'),
                            (703, '9100703', 'Sara', 'Vidal'),
                            (705, '9100705', 'Ana', 'Quispe'),
                            (708, '9100708', 'Rita', 'Paz')) AS p(id, ci, nombre, apellido)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id, is_speaker_eligible) VALUES (701, false), (705, false);
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT u.id, u.person_id, u.username, u.username || '@example.test', 'hash', s.id FROM user_status s,
                    (VALUES (801, 701, 'diego'), (803, 703, 'sara'), (805, 705, 'ana'), (806, 708, 'rita'))
                        AS u(id, person_id, username)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader_training_level
                (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at,
                 withdrawal_reason, withdrawn_by_user_id, withdrawn_at)
            VALUES
                (705, 961, 'MANUAL_REGISTRATION', '2025-08-10', 806, '2025-08-11T12:00:00Z', NULL, NULL, NULL),
                (705, 962, 'MANUAL_REGISTRATION', '2026-10-01', 806, '2026-10-01T12:00:00Z',
                    'Otorgado por error', 806, '2026-11-02T15:00:00Z');

            INSERT INTO training_module_session_status (id, code, name) VALUES (91, 'PLANNED', 'Planificada');
            INSERT INTO enrollment_source (id, code, name) VALUES (91, 'TEST', 'Prueba');
            INSERT INTO training_module_session (id, training_module_id, training_module_session_status_id)
                VALUES (930, 900, 91), (920, 902, 91), (925, 903, 91), (935, 901, 91);
            INSERT INTO training_module_schedule (id, training_module_session_id, part_number, session_date, start_time, end_time, modality, status)
                VALUES (931, 930, 1, '2026-11-20', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED'),
                       (932, 930, 2, '2026-11-27', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED'),
                       (921, 920, 1, '2024-12-04', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED'),
                       (926, 925, 1, '2024-12-05', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED'),
                       (936, 935, 1, '2026-11-21', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED'),
                       (937, 935, 2, '2026-11-28', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED'),
                       (938, 935, 3, '2026-12-05', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED');
            INSERT INTO training_module_enrollment (id, training_module_session_id, person_id, enrollment_source_id, formation_condition, had_account)
                VALUES (941, 930, 705, 91, 'LEADER', true), (942, 930, 701, 91, 'LEADER', true),
                       (951, 920, 705, 91, 'LEADER', true), (956, 925, 705, 91, 'LEADER', true);
            INSERT INTO module_approval (training_module_enrollment_id, approved, approval_date, evaluated_at)
                VALUES (951, true, '2024-12-04', '2024-12-04T20:00:00Z'),
                       (956, true, '2024-12-05', '2024-12-05T20:00:00Z');
            """
        );

    private async Task FinishProgrammingAsync()
    {
        Authenticate(Sara);
        foreach (
            var (schedule, diegoPresent) in new[] { (FirstSchedule, true), (LastSchedule, false) }
        )
        {
            using var response = await client.PostAsJsonAsync(
                $"/api/v1/sessions/{schedule}/attendance-list",
                new
                {
                    entries = new[]
                    {
                        new { enrollmentId = AnaEnrollment, present = true },
                        new { enrollmentId = DiegoEnrollment, present = diegoPresent },
                    },
                }
            );
            Assert.True(
                response.StatusCode == HttpStatusCode.Created,
                await response.Content.ReadAsStringAsync()
            );
        }
    }

    private async Task<long> EnrollDiegoInGroupsProgrammingAsync()
    {
        Authenticate(Diego);
        using var response = await client.PostAsync(
            $"/api/v1/calendar/sessions/{GroupsProgramming}/enrollments",
            null
        );
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, body);
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty("enrollmentId").GetInt64();
    }

    private async Task RecordGroupsListsAsync(
        long enrollment,
        params (long Schedule, bool Present)[] lists
    )
    {
        Authenticate(Sara);
        foreach (var (schedule, present) in lists)
        {
            using var response = await client.PostAsJsonAsync(
                $"/api/v1/sessions/{schedule}/attendance-list",
                new { entries = new[] { new { enrollmentId = enrollment, present } } }
            );
            Assert.True(
                response.StatusCode == HttpStatusCode.Created,
                await response.Content.ReadAsStringAsync()
            );
        }
    }

    private async Task CorrectGroupsAttendanceAsync(long enrollment, long schedule, bool present)
    {
        Authenticate(Sara);
        using var response = await client.PostAsJsonAsync(
            $"/api/v1/sessions/{schedule}/attendance-list/corrections",
            new
            {
                entries = new[] { new { enrollmentId = enrollment, present } },
                reason = "Planilla física",
            }
        );
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync()
        );
    }

    private async Task<long> UploadCertificateAsync()
    {
        Authenticate(Rita);
        var file = new ByteArrayContent(PdfBytes);
        file.Headers.ContentType = MediaTypeHeaderValue.Parse("application/pdf");
        using var form = new MultipartFormDataContent
        {
            { new StringContent("PRIOR_MODULE_CERTIFICATE"), "purpose" },
            { file, "file", "certificado.pdf" },
        };
        using var response = await client.PostAsync("/api/v1/files", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetInt64();
    }

    private async Task<History> GetAsync(string path)
    {
        var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<History>(body, JsonSerializerOptions.Web)!;
    }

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

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string type
    )
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, body);
        Assert.Equal(type, (JsonSerializer.Deserialize<ProblemDetails>(body))!.Type);
    }
}
