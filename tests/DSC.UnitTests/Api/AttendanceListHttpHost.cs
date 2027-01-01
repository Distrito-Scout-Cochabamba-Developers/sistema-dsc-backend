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
/// Host HTTP real con PostgreSQL efímero para la lista de asistencia. "Hoy" en Bolivia es el 3 de diciembre.
/// Programación 900 (vigente): sesión 901 del 26/11 (Olga), 902 de hoy y 903 del 10/12 (Diego).
/// Inscritos: Ana (dirigente), Beto (inscripción histórica sin modalidad) y Luis (Rover sin cuenta).
/// Programación 910 (cancelada): sesión 911 de hoy (Diego), con Ana inscrita.
/// </summary>
public abstract class AttendanceListHttpHost(RequirementsPostgres postgres) : IAsyncLifetime
{
    protected const long PastSchedule = 901;
    protected const long TodaySchedule = 902;
    protected const long FutureSchedule = 903;
    protected const long CancelledSchedule = 911;
    protected const long Programming = 900;

    protected const long AnaEnrollment = 941;
    protected const long BetoEnrollment = 942;
    protected const long LuisEnrollment = 943;
    protected const long CancelledAnaEnrollment = 951;

    protected static readonly Actor Diego = new(801, 701, "SCOUT_LEADER");
    protected static readonly Actor Olga = new(802, 702, "SCOUT_LEADER");
    protected static readonly Actor Sara = new(803, 703, "DISTRICT_SECRETARY");
    protected static readonly Actor Carla = new(804, 704, "ADULT_RESOURCES_COORDINATOR");
    protected static readonly Actor Ana = new(805, 705, "SCOUT_LEADER");
    protected static readonly Actor DiegoAsSecretary = Diego with { Role = "DISTRICT_SECRETARY" };

    protected static Actor ActorNamed(string name) =>
        name switch
        {
            nameof(Diego) => Diego,
            nameof(Sara) => Sara,
            nameof(Carla) => Carla,
            nameof(DiegoAsSecretary) => DiegoAsSecretary,
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };

    protected static readonly DateTimeOffset Now = new(2026, 12, 3, 16, 0, 0, TimeSpan.Zero);

    private static readonly SymmetricSecurityKey Key = new(
        Encoding.UTF8.GetBytes("test-only-key-not-a-production-secret-1234567890")
    );

    protected ScoutDbContext db = null!;
    private RequirementsPostgres.DatabaseLease dbLease = null!;
    protected WebApplication app = null!;
    protected HttpClient client = null!;
    protected readonly FixedClock clock = new(Now);

    protected sealed record Actor(long UserId, long PersonId, string Role);

    protected sealed record UserRef(long UserId, long PersonId, string FullName);

    protected sealed record Attendee(
        long EnrollmentId,
        long PersonId,
        string FirstName,
        string LastName,
        string CiNumber,
        string? CiExtension,
        string AttendeeType,
        bool? Present
    );

    protected sealed record AttendanceList(
        long ScheduleId,
        long ProgrammingId,
        string ModuleName,
        string SessionDate,
        bool Cancelled,
        bool IsRecorded,
        UserRef? RecordedBy,
        DateTimeOffset? RecordedAt,
        bool CanRecord,
        bool CanCorrect,
        Attendee[] Attendees,
        string? RecordingBlock
    );

    protected sealed record SessionItem(
        long ScheduleId,
        long ProgrammingId,
        string ModuleName,
        int PartNumber,
        string SessionDate,
        string StartTime,
        string EndTime,
        bool Cancelled,
        bool IsRecorded,
        bool CanRecord,
        string? RecordingBlock
    );

    protected sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    protected static string ListPath(long scheduleId) =>
        $"/api/v1/sessions/{scheduleId}/attendance-list";

    protected const string SessionsPath = "/api/v1/attendance-lists/sessions";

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
            .AddApplicationPart(typeof(AttendanceListsController).Assembly);
        builder.Services.AddSingleton<TimeProvider>(clock);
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
        await dbLease.DisposeAsync();
    }

    private Task SeedAsync() =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO training_module_session_status (id, code, name)
                VALUES (91, 'PLANNED', 'Planificada'), (92, 'CANCELLED', 'Cancelada');
            INSERT INTO enrollment_source (id, code, name) VALUES (91, 'TEST', 'Prueba');
            INSERT INTO training_module (id, name) VALUES (900, 'Módulo 3 - Programa de jóvenes');

            INSERT INTO person (id, id_card, id_card_extension, first_name, middle_name, first_last_name, second_last_name, person_status_id)
                SELECT p.id, p.ci, p.ext, p.nombre, p.segundo, p.apellido, p.materno, s.id FROM person_status s,
                    (VALUES (701, '9100701', NULL, 'Diego', NULL, 'Flores', NULL),
                            (702, '9100702', NULL, 'Olga', NULL, 'Rocha', NULL),
                            (703, '9100703', NULL, 'Sara', NULL, 'Vidal', NULL),
                            (704, '9100704', NULL, 'Carla', NULL, 'Mendez', NULL),
                            (705, '9100705', 'CB', 'Ana', 'María', 'Quispe', 'Mamani'),
                            (706, '9100706', NULL, 'Beto', NULL, 'Arce', NULL),
                            (707, '7000001', 'LP', 'Luis', NULL, 'Choque', NULL))
                        AS p(id, ci, ext, nombre, segundo, apellido, materno)
                WHERE s.code = 'ACTIVE';
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT u.id, u.person_id, u.username, u.username || '@example.test', 'hash', s.id FROM user_status s,
                    (VALUES (801, 701, 'diego'), (802, 702, 'olga'), (803, 703, 'sara'),
                            (804, 704, 'carla'), (805, 705, 'ana')) AS u(id, person_id, username)
                WHERE s.code = 'ACTIVE';

            INSERT INTO training_module_session (id, training_module_id, training_module_session_status_id)
                VALUES (900, 900, 91), (910, 900, 92);
            INSERT INTO training_module_schedule (id, training_module_session_id, part_number, session_date, start_time, end_time, modality, status)
                VALUES (901, 900, 1, '2026-11-26', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED'),
                       (902, 900, 2, '2026-12-03', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED'),
                       (903, 900, 3, '2026-12-10', '09:00', '12:00', 'IN_PERSON', 'SCHEDULED'),
                       (911, 910, 1, '2026-12-03', '14:00', '17:00', 'IN_PERSON', 'SCHEDULED');
            INSERT INTO training_module_instructor (training_module_schedule_id, person_id, user_id)
                VALUES (901, 702, 802), (902, 701, 801), (903, 701, 801), (911, 701, 801);
            INSERT INTO training_module_enrollment (id, training_module_session_id, person_id, enrollment_source_id, formation_condition, had_account)
                VALUES (941, 900, 705, 91, 'LEADER', true), (942, 900, 706, 91, NULL, false), (943, 900, 707, 91, 'ROVER', false),
                       (951, 910, 705, 91, 'LEADER', true);
            """
        );

    protected void Authenticate(Actor actor)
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

    protected static object Entries(params (long EnrollmentId, bool Present)[] entries) =>
        new
        {
            entries = entries.Select(e => new
            {
                enrollmentId = e.EnrollmentId,
                present = e.Present,
            }),
        };

    protected static object AllOf(bool ana, bool beto, bool luis) =>
        Entries((AnaEnrollment, ana), (BetoEnrollment, beto), (LuisEnrollment, luis));

    protected Task<HttpResponseMessage> RecordAsync(long scheduleId, object payload) =>
        client.PostAsJsonAsync(ListPath(scheduleId), payload);

    protected async Task<AttendanceList> GetListAsync(long scheduleId) =>
        (await client.GetFromJsonAsync<AttendanceList>(ListPath(scheduleId)))!;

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
