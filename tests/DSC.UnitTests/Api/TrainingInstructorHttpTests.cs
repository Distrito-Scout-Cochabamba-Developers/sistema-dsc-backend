using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using DSC.Api;
using DSC.Api.Controllers;
using DSC.Api.Conventions;
using DSC.Api.Middlewares;
using DSC.Application;
using DSC.Application.DTOs;
using DSC.Domain.Entities;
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
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 6")]
public class TrainingInstructorHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const string CandidatesUrl = "/api/v1/admin/instructors/candidates";
    private const string CreateSessionUrl = "/api/v1/admin/modules/1/sessions";
    private const string CalendarUrl = "/api/v1/calendar/sessions";
    private static readonly SymmetricSecurityKey Key = new(new byte[32]);

    private RequirementsPostgres.DatabaseLease dbLease = null!;

    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;

    private User activeLeader = null!;
    private User inactiveUser = null!;
    private User roverWithAccount = null!;
    private Person roverWithoutAccount = null!;

    public async Task InitializeAsync()
    {
        dbLease = await postgres.CreateDatabase();
        db = dbLease.Context;
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();

        var activePersonStatus = await db.PersonStatuses.SingleAsync(x => x.Code == "ACTIVE");
        var activeUserStatus = await db.UserStatuses.SingleAsync(x => x.Code == "ACTIVE");
        var inactiveUserStatus = new UserStatus { Code = "INACTIVE", Name = "Inactivo" };
        db.UserStatuses.Add(inactiveUserStatus);

        var caeRole = new Role
        {
            Code = "ADULT_RESOURCES_COORDINATOR",
            Name = "CAE",
            IsActive = true,
        };
        db.Roles.Add(caeRole);

        activeLeader = new User
        {
            Username = "daniel.vargas",
            Email = "daniel.vargas@example.test",
            Password = "secret-password-hash",
            UserStatus = activeUserStatus,
            Person = new Person
            {
                IdCard = "9000005",
                FirstName = "Daniel",
                FirstLastName = "Vargas",
                PersonStatus = activePersonStatus,
                FormationCondition = "LEADER",
            },
            UserRoles = [new UserRole { Role = caeRole, ValidFrom = new DateOnly(2026, 1, 1) }],
        };

        inactiveUser = new User
        {
            Username = "carlos.inactivo",
            Email = "carlos@example.test",
            Password = "secret-password-hash",
            UserStatus = inactiveUserStatus,
            Person = new Person
            {
                IdCard = "9000099",
                FirstName = "Carlos",
                FirstLastName = "Inactivo",
                PersonStatus = activePersonStatus,
            },
        };

        roverWithAccount = new User
        {
            Username = "mario.rover",
            Email = "mario@example.test",
            Password = "secret-password-hash",
            UserStatus = activeUserStatus,
            Person = new Person
            {
                IdCard = "7000002",
                FirstName = "Mario",
                FirstLastName = "RoverCuenta",
                PersonStatus = activePersonStatus,
                FormationCondition = "ROVER",
            },
        };

        roverWithoutAccount = new Person
        {
            IdCard = "7000001",
            FirstName = "Luis",
            FirstLastName = "Rover",
            PersonStatus = activePersonStatus,
            FormationCondition = "ROVER",
        };

        db.Users.AddRange(activeLeader, inactiveUser, roverWithAccount);
        db.Persons.Add(roverWithoutAccount);
        await db.SaveChangesAsync();

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(AdminCatalogController).Assembly);
        builder.Services.AddApplication();
        builder.Services.AddSingleton<TimeProvider>(
            new FixedClock(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero))
        );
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
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    RoleClaimType = "roles",
                };
            });
        builder.Services.AddAuthorization();
        app = builder.Build();
        app.UseMiddleware<GlobalExceptionHandlingMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        client = new HttpClient
        {
            BaseAddress = new Uri(
                app.Services.GetRequiredService<IServer>()
                    .Features.Get<IServerAddressesFeature>()!
                    .Addresses.Single()
            ),
        };
    }

    [Fact]
    public async Task CandidatesEndpoint_RequiresSessionAdminRoles_AndReturnsOnlyActiveNonRoverLeaders()
    {
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.GetAsync(CandidatesUrl)).StatusCode
        );

        Authenticate("BRANCH_COMMISSIONER");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(CandidatesUrl)).StatusCode);

        Authenticate("ADULT_RESOURCES_COORDINATOR");
        var response = await client.GetAsync($"{CandidatesUrl}?search=daniel");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-password-hash", body);
        Assert.DoesNotContain("9000005", body);

        var candidates =
            await response.Content.ReadFromJsonAsync<InternalInstructorCandidateDto[]>();
        var candidate = Assert.Single(candidates!);
        Assert.Equal(activeLeader.Id, candidate.UserId);
        Assert.Equal(activeLeader.PersonId, candidate.PersonId);
        Assert.Equal("Daniel Vargas", candidate.FullName);
        Assert.Equal("daniel.vargas@example.test", candidate.Email);
        Assert.Contains("ADULT_RESOURCES_COORDINATOR", candidate.Roles);

        var inactiveResults = await client.GetFromJsonAsync<InternalInstructorCandidateDto[]>(
            $"{CandidatesUrl}?search=Carlos"
        );
        Assert.Empty(inactiveResults!);

        var roverResults = await client.GetFromJsonAsync<InternalInstructorCandidateDto[]>(
            $"{CandidatesUrl}?search=Rover"
        );
        Assert.Empty(roverResults!);
    }

    [Fact]
    public async Task ScheduleWithInternalAndExternalInstructors_PersistsAndPublishesToCalendar()
    {
        Authenticate("ADMIN");

        using var response = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                instructor = TestInstructor.Common,
                schedules = new object[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        partNumber = 1,
                        instructor = new { type = "INTERNAL", userId = activeLeader.Id },
                    },
                    new
                    {
                        sessionDate = "2026-12-06",
                        startTime = "14:00:00",
                        endTime = "18:00:00",
                        modality = "IN_PERSON",
                        partNumber = 2,
                        instructor = new
                        {
                            type = "EXTERNAL",
                            externalName = "Lic. Patricia Gómez",
                            externalPhone = "70755511",
                            externalInstitution = "Universidad Católica",
                        },
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        Assert.NotNull(created.Instructor);
        Assert.Equal("INTERNAL", created.Instructor!.Type);
        Assert.Equal("Daniel Vargas", created.Instructor.FullName);
        Assert.Equal(2, created.Instructors?.Count);

        client.DefaultRequestHeaders.Authorization = null;
        var calendar = (await client.GetFromJsonAsync<CalendarSessionDto[]>(CalendarUrl))!;
        var item = Assert.Single(calendar, s => s.Id == created.Id);
        Assert.Equal("INTERNAL", item.Instructors![0].Type);
        Assert.Equal("Daniel Vargas", item.Instructors[0].FullName);
        Assert.Equal((short)1, item.Instructors[0].PartNumber);

        Assert.Equal("EXTERNAL", item.Instructors[1].Type);
        Assert.Equal("Lic. Patricia Gómez", item.Instructors[1].FullName);
        Assert.Equal("70755511", item.Instructors[1].Phone);
        Assert.Equal("Universidad Católica", item.Instructors[1].Institution);
        Assert.Equal((short)2, item.Instructors[1].PartNumber);
    }

    [Fact]
    public async Task ScheduleWithInvalidInstructor_Returns400ProblemDetails()
    {
        Authenticate("DISTRICT_SECRETARY");

        using var inactiveResp = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        instructor = new { type = "INTERNAL", userId = inactiveUser.Id },
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.BadRequest, inactiveResp.StatusCode);

        using var roverResp = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        instructor = new { type = "INTERNAL", personId = roverWithoutAccount.Id },
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.BadRequest, roverResp.StatusCode);

        using var incompleteExternalResp = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        instructor = new
                        {
                            type = "EXTERNAL",
                            externalName = "Sin Teléfono",
                            externalPhone = "",
                        },
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.BadRequest, incompleteExternalResp.StatusCode);
    }

    [Fact]
    public async Task MigrationPreservesHistoricalInstructorsAndBackfillsUserId()
    {
        const string previous = "20261124235959_AddFormationCondition";
        await using var historicalLease = await postgres.CreateDatabase(
            migrate: false,
            seed: false
        );
        var historical = historicalLease.Context;
        var migrator = historical.GetService<IMigrator>();
        await migrator.MigrateAsync(previous);

        await historical.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO person_status (id, code, name) VALUES (99, 'TEST_HIST', 'Test') ON CONFLICT DO NOTHING;
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
            VALUES (99, '1234567', 'Persona', 'Prueba', (SELECT id FROM person_status LIMIT 1));
            INSERT INTO user_status (id, code, name) VALUES (99, 'TEST_HIST', 'Test') ON CONFLICT DO NOTHING;
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
            VALUES (99, 99, 'persona.prueba', 'persona@example.test', 'hash', (SELECT id FROM user_status LIMIT 1));
            INSERT INTO training_module (id, name) VALUES (99, 'Módulo ficticio');
            INSERT INTO training_module_session_status (id, code, name) VALUES (99, 'PLANNED_HIST', 'Planificada') ON CONFLICT DO NOTHING;
            INSERT INTO training_module_session (id, training_module_id, training_module_session_status_id)
            VALUES (99, 99, (SELECT id FROM training_module_session_status LIMIT 1));
            INSERT INTO training_module_schedule (training_module_session_id, session_date, start_time, end_time)
            VALUES (99, '2026-12-05', '09:00', '12:00');
            INSERT INTO training_module_instructor (training_module_session_id, person_id)
            VALUES (99, 99);
            """
        );

        await migrator.MigrateAsync();

        var migrated = await historical.TrainingModuleInstructors.SingleAsync();
        Assert.Equal(DSC.Domain.Enums.InstructorType.Internal, migrated.InstructorType);
        Assert.Equal(99L, migrated.PersonId);
        Assert.Equal(99L, migrated.UserId);
        Assert.Empty(await historical.Database.GetPendingMigrationsAsync());
    }

    private void Authenticate(string role)
    {
        var token = new JwtSecurityToken(
            claims: [new Claim("roles", role)],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            new JwtSecurityTokenHandler().WriteToken(token)
        );
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (app is not null)
            await app.DisposeAsync();
        if (db is not null)
            await dbLease.DisposeAsync();
    }
}
