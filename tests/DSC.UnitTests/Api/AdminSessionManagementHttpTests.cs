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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace DSC.UnitTests.Api;

[Collection("Training requirements PostgreSQL 4")]
public class AdminSessionManagementHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const string CreateSessionUrl = "/api/v1/admin/modules/1/sessions";
    private const string ListSessionsUrl = "/api/v1/admin/sessions";
    private const string ListModuleSessionsUrl = "/api/v1/admin/modules/1/sessions";
    private const string CalendarUrl = "/api/v1/calendar/sessions";
    private static readonly SymmetricSecurityKey Key = new(new byte[32]);

    private RequirementsPostgres.DatabaseLease dbLease = null!;

    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;
    private readonly MutableClock clock = new(
        new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero) // 10:00 -04:00
    );

    private User activeLeader = null!;
    private Person participant1 = null!;
    private Person participant2 = null!;
    private Facility facilityA = null!;
    private Facility facilityB = null!;

    public async Task InitializeAsync()
    {
        dbLease = await postgres.CreateDatabase();
        db = dbLease.Context;
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();

        var activePersonStatus = await db.PersonStatuses.SingleAsync(x => x.Code == "ACTIVE");
        var activeUserStatus = await db.UserStatuses.SingleAsync(x => x.Code == "ACTIVE");

        activeLeader = new User
        {
            Username = "daniel.vargas",
            Email = "daniel.vargas@example.test",
            Password = "hash",
            UserStatus = activeUserStatus,
            Person = new Person
            {
                IdCard = "9000101",
                FirstName = "Daniel",
                FirstLastName = "Vargas",
                PersonStatus = activePersonStatus,
                FormationCondition = "LEADER",
            },
        };
        participant1 = new Person
        {
            IdCard = "9000102",
            FirstName = "Ana",
            FirstLastName = "Quispe",
            PersonStatus = activePersonStatus,
            FormationCondition = "LEADER",
        };
        participant2 = new Person
        {
            IdCard = "9000103",
            FirstName = "Luis",
            FirstLastName = "Mamani",
            PersonStatus = activePersonStatus,
            FormationCondition = "ROVER",
        };
        db.Users.Add(activeLeader);
        db.Persons.AddRange(participant1, participant2);

        facilityA = new Facility
        {
            Name = "Casa Distrital",
            Capacity = 25,
            IsActive = true,
        };
        facilityB = new Facility
        {
            Name = "Campo Escuela",
            Capacity = 40,
            IsActive = true,
        };
        db.Facilities.AddRange(facilityA, facilityB);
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
        builder.Services.AddSingleton<TimeProvider>(clock);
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

    [Theory]
    [InlineData("remove")]
    [InlineData("date")]
    [InlineData("add")]
    [InlineData("metadata")]
    public async Task EditingSessionStructureWithRecordedAttendanceReturnsConflict(string change)
    {
        Authenticate("ADMIN", activeLeader.Id);
        using var createdResponse = await client.PostAsJsonAsync(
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
                        facilityId = facilityA.Id,
                    },
                    new
                    {
                        sessionDate = "2026-12-06",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facilityA.Id,
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = (await createdResponse.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        var schedules = await db
            .TrainingModuleSchedules.AsNoTracking()
            .Where(s => s.TrainingModuleSessionId == created.Id)
            .OrderBy(s => s.SessionDate)
            .ToListAsync();
        db.AttendanceLists.Add(
            new AttendanceList
            {
                TrainingModuleScheduleId = schedules[0].Id,
                TrainingModuleSessionId = created.Id,
                RecordedByUserId = activeLeader.Id,
                RecordedAt = clock.GetUtcNow().UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        var blocks = new List<object>();
        if (change != "remove")
            blocks.Add(
                new
                {
                    id = schedules[0].Id,
                    partNumber = 1,
                    sessionDate = change == "date" ? "2026-12-07" : "2026-12-05",
                    startTime = "08:30:00",
                    endTime = "12:30:00",
                    modality = "IN_PERSON",
                    facilityId = facilityA.Id,
                }
            );
        blocks.Add(
            new
            {
                id = schedules[1].Id,
                partNumber = 2,
                sessionDate = "2026-12-06",
                startTime = "08:30:00",
                endTime = "12:30:00",
                modality = "IN_PERSON",
                facilityId = facilityA.Id,
            }
        );
        if (change == "add")
            blocks.Add(
                new
                {
                    partNumber = 3,
                    sessionDate = "2026-12-08",
                    startTime = "08:30:00",
                    endTime = "12:30:00",
                    modality = "IN_PERSON",
                    facilityId = facilityA.Id,
                }
            );
        using var response = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new { instructor = TestInstructor.Common, schedules = blocks }
        );
        Assert.Equal(
            change == "metadata" ? HttpStatusCode.OK : HttpStatusCode.Conflict,
            response.StatusCode
        );
        if (change != "metadata")
            Assert.Contains("asistencia", await response.Content.ReadAsStringAsync());
        Assert.Equal(
            2,
            await db.TrainingModuleSchedules.CountAsync(s =>
                s.TrainingModuleSessionId == created.Id
            )
        );
        Assert.True(
            await db.AttendanceLists.AnyAsync(l => l.TrainingModuleScheduleId == schedules[0].Id)
        );
    }

    [Fact]
    public async Task AssigningSomeoneEnrolledAsSpeakerCancelsOnlyTheirEnrollment()
    {
        var (sessionId, scheduleId) = await ProgramWithEnrolledAsync(
            activeLeader.PersonId,
            participant1.Id
        );

        using var response = await AssignLeaderAsync(sessionId, scheduleId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!;
        Assert.Equal([activeLeader.Person.FullName], updated.CancelledEnrollments!);
        Assert.Equal(1, updated.EnrolledCount);
        Assert.Equal([participant1.Id], await EnrolledAsync(sessionId));

        using var again = await AssignLeaderAsync(sessionId, scheduleId);
        var unchanged = (await again.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!;
        Assert.Empty(unchanged.CancelledEnrollments ?? []);
    }

    [Fact]
    public async Task SomeoneWithRecordedAttendanceCannotBecomeSpeaker()
    {
        var (sessionId, scheduleId) = await ProgramWithEnrolledAsync(activeLeader.PersonId);
        db.AttendanceLists.Add(
            new AttendanceList
            {
                TrainingModuleScheduleId = scheduleId,
                TrainingModuleSessionId = sessionId,
                RecordedByUserId = activeLeader.Id,
                RecordedAt = clock.GetUtcNow().UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        using var response = await AssignLeaderAsync(sessionId, scheduleId);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal([activeLeader.PersonId], await EnrolledAsync(sessionId));
        Assert.False(
            await db.TrainingModuleInstructors.AnyAsync(x =>
                x.TrainingModuleScheduleId == scheduleId && x.PersonId == activeLeader.PersonId
            )
        );
    }

    private async Task<(long SessionId, long ScheduleId)> ProgramWithEnrolledAsync(
        params long[] personIds
    )
    {
        Authenticate("ADMIN", activeLeader.Id);
        using var response = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new { instructor = TestInstructor.Common, schedules = new[] { Block(null, null) } }
        );
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sessionId = (await response.Content.ReadFromJsonAsync<CalendarSessionDto>())!.Id;
        var source = new EnrollmentSource { Code = "PRUEBA_DISERTANTE", Name = "Prueba" };
        db.TrainingModuleEnrollments.AddRange(
            personIds.Select(id => new TrainingModuleEnrollment
            {
                TrainingModuleSessionId = sessionId,
                PersonId = id,
                EnrollmentSource = source,
            })
        );
        await db.SaveChangesAsync();
        return (
            sessionId,
            await db
                .TrainingModuleSchedules.Where(x => x.TrainingModuleSessionId == sessionId)
                .Select(x => x.Id)
                .SingleAsync()
        );
    }

    private Task<HttpResponseMessage> AssignLeaderAsync(long sessionId, long scheduleId) =>
        client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{sessionId}",
            new
            {
                schedules = new[]
                {
                    Block(scheduleId, new { type = "INTERNAL", userId = activeLeader.Id }),
                },
            }
        );

    private object Block(long? id, object? instructor) =>
        new
        {
            id,
            partNumber = 1,
            sessionDate = "2026-12-05",
            startTime = "08:30:00",
            endTime = "12:30:00",
            modality = "IN_PERSON",
            facilityId = facilityA.Id,
            instructor,
        };

    private Task<long[]> EnrolledAsync(long sessionId) =>
        db
            .TrainingModuleEnrollments.Where(x => x.TrainingModuleSessionId == sessionId)
            .Select(x => x.PersonId)
            .ToArrayAsync();

    [Fact]
    public async Task AuthorizedRoles_CanListAndEditSessionPreservingEnrollmentsAndEvaluations()
    {
        Authenticate("SCOUT_LEADER");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(ListSessionsUrl)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.GetAsync(ListModuleSessionsUrl)).StatusCode
        );

        Authenticate("ADMIN", activeLeader.Id);
        using var createResp = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = 10,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facilityA.Id,
                        customLocation = "Salón 1",
                        instructor = new { type = "INTERNAL", userId = activeLeader.Id },
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = (await createResp.Content.ReadFromJsonAsync<CalendarSessionDto>())!;

        // Inscribir 2 participantes y registrar evaluación ligada al instructor
        var source =
            await db.EnrollmentSources.FirstOrDefaultAsync(x => x.Code == "AUTHENTICATED_USER")
            ?? new EnrollmentSource { Code = "AUTHENTICATED_USER", Name = "Usuario autenticado" };
        if (source.Id == 0)
        {
            db.EnrollmentSources.Add(source);
            await db.SaveChangesAsync();
        }
        var enrollment1 = new TrainingModuleEnrollment
        {
            TrainingModuleSessionId = created.Id,
            PersonId = participant1.Id,
            EnrollmentSourceId = source.Id,
        };
        var enrollment2 = new TrainingModuleEnrollment
        {
            TrainingModuleSessionId = created.Id,
            PersonId = participant2.Id,
            EnrollmentSourceId = source.Id,
        };
        db.TrainingModuleEnrollments.AddRange(enrollment1, enrollment2);
        await db.SaveChangesAsync();

        var instructorEntity = await db.TrainingModuleInstructors.SingleAsync(i =>
            i.Schedule.TrainingModuleSessionId == created.Id
        );
        var evaluatorType = new EvaluatorType { Code = "PARTICIPANT", Name = "Participante" };
        db.EvaluatorTypes.Add(evaluatorType);
        await db.SaveChangesAsync();
        db.TrainingModuleEvaluations.Add(
            new TrainingModuleEvaluation
            {
                TrainingModuleInstructorId = instructorEntity.Id,
                EvaluatorTypeId = evaluatorType.Id,
                TrainingModuleEnrollmentId = enrollment1.Id,
                EvaluatorPersonId = participant1.Id,
            }
        );
        await db.SaveChangesAsync();

        // Listar sesiones como CAE
        Authenticate("ADULT_RESOURCES_COORDINATOR");
        var listed = (
            await client.GetFromJsonAsync<AdminModuleSessionDto[]>(ListModuleSessionsUrl)
        )!;
        var adminSession = Assert.Single(listed);
        Assert.True(adminSession.IsEditable);
        Assert.Equal(2, adminSession.EnrolledCount);
        Assert.Equal(10, adminSession.Capacity);
        var originalBlockId = Assert.Single(adminSession.Schedules).Id;

        // Editar como DISTRICT_SECRETARY: fechas, lugar, disertante externo, nuevo bloque y reducir cupo a 2
        Authenticate("DISTRICT_SECRETARY");
        using var updateResp = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new
            {
                capacity = 2,
                isRegistrationOpen = true,
                instructor = TestInstructor.Common,
                schedules = new object[]
                {
                    new
                    {
                        id = originalBlockId,
                        partNumber = 1,
                        sessionDate = "2026-12-06",
                        startTime = "09:00:00",
                        endTime = "13:00:00",
                        modality = "IN_PERSON",
                        facilityId = facilityB.Id,
                        customLocation = "Salón B",
                        instructor = new
                        {
                            type = "EXTERNAL",
                            externalName = "Lic. Patricia Gómez",
                            externalPhone = "70755511",
                            externalInstitution = "ASB",
                        },
                    },
                    new
                    {
                        partNumber = 2,
                        sessionDate = "2026-12-07",
                        startTime = "14:00:00",
                        endTime = "18:00:00",
                        modality = "IN_PERSON",
                        facilityId = facilityB.Id,
                        instructor = new { type = "INTERNAL", userId = activeLeader.Id },
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = (await updateResp.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!;
        Assert.Equal(2, updated.Capacity);
        Assert.Equal(2, updated.EnrolledCount);
        Assert.Equal(2, updated.Schedules.Count);
        Assert.Equal("EXTERNAL", updated.Schedules[0].Instructor?.Type);
        Assert.Equal("Lic. Patricia Gómez", updated.Schedules[0].Instructor?.FullName);

        // Calendario refleja cambios e inscripciones/evaluación siguen intactas
        client.DefaultRequestHeaders.Authorization = null;
        var calendar = (await client.GetFromJsonAsync<CalendarSessionDto[]>(CalendarUrl))!;
        var calSession = Assert.Single(calendar, item => item.Id == created.Id);
        Assert.Equal(2, calSession.Capacity);
        Assert.Equal(2, calSession.EnrolledCount);
        Assert.Equal(0, calSession.RemainingSeats);
        Assert.Equal("Campo Escuela · Salón B", calSession.Location);
        Assert.Equal("Lic. Patricia Gómez", calSession.Instructor?.FullName);

        Assert.Equal(
            2,
            await db.TrainingModuleEnrollments.CountAsync(e =>
                e.TrainingModuleSessionId == created.Id
            )
        );
        Assert.Equal(1, await db.TrainingModuleEvaluations.CountAsync());
    }

    [Fact]
    public async Task UpdateSession_RejectsPastDateWith400_AndCapacityBelowEnrolledWith409()
    {
        Authenticate("ADMIN");
        using var createResp = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = 5,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                    },
                },
            }
        );
        var created = (await createResp.Content.ReadFromJsonAsync<CalendarSessionDto>())!;

        var source = new EnrollmentSource { Code = "TEST_SRC", Name = "Test" };
        db.EnrollmentSources.Add(source);
        await db.SaveChangesAsync();
        db.TrainingModuleEnrollments.AddRange(
            new TrainingModuleEnrollment
            {
                TrainingModuleSessionId = created.Id,
                PersonId = participant1.Id,
                EnrollmentSourceId = source.Id,
            },
            new TrainingModuleEnrollment
            {
                TrainingModuleSessionId = created.Id,
                PersonId = participant2.Id,
                EnrollmentSourceId = source.Id,
            }
        );
        await db.SaveChangesAsync();

        // Fecha pasada -> 400
        using var pastResp = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new
            {
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-11-30",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.BadRequest, pastResp.StatusCode);

        // Cupo < enrolledCount -> 409
        using var lowCapResp = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new
            {
                capacity = 1,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.Conflict, lowCapResp.StatusCode);
    }

    [Fact]
    public async Task UpdateSession_AfterEndOrCancelled_Returns409Conflict()
    {
        Authenticate("ADMIN");
        using var createResp = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = 5,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-02",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                    },
                },
            }
        );
        var created = (await createResp.Content.ReadFromJsonAsync<CalendarSessionDto>())!;

        // Avanzar reloj exactamente al momento de finalización (2026-12-02 12:30:00 -04:00 == 16:30:00Z)
        clock.UtcNow = new DateTimeOffset(2026, 12, 2, 16, 30, 0, TimeSpan.Zero);

        var listedAfterEnd = (
            await client.GetFromJsonAsync<AdminModuleSessionDto[]>(ListSessionsUrl)
        )!;
        Assert.False(Assert.Single(listedAfterEnd).IsEditable);

        using var putAfterEnd = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new
            {
                capacity = 10,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-10",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.Conflict, putAfterEnd.StatusCode);

        // Regresar reloj antes del fin y probar estado CANCELLED
        clock.UtcNow = new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero);
        var cancelledStatus = new TrainingModuleSessionStatus
        {
            Code = "CANCELLED",
            Name = "Cancelada",
        };
        db.TrainingModuleSessionStatuses.Add(cancelledStatus);
        await db.SaveChangesAsync();

        await db
            .TrainingModuleSessions.Where(s => s.Id == created.Id)
            .ExecuteUpdateAsync(setters =>
                setters.SetProperty(s => s.TrainingModuleSessionStatusId, cancelledStatus.Id)
            );
        Assert.Equal(
            HttpStatusCode.Conflict,
            (
                await client.PutAsJsonAsync(
                    $"/api/v1/admin/sessions/{created.Id}",
                    new
                    {
                        capacity = 10,
                        instructor = TestInstructor.Common,
                        schedules = new[]
                        {
                            new
                            {
                                sessionDate = "2026-12-10",
                                startTime = "08:30:00",
                                endTime = "12:30:00",
                                modality = "IN_PERSON",
                            },
                        },
                    }
                )
            ).StatusCode
        );
    }

    [Fact]
    public async Task SessionLifecycle_CreateEditCancel_RecordsHistoryAndBlocksEditsAndEnrollments()
    {
        // Rol sin permisos administrativos -> 403
        Authenticate("SCOUT_LEADER", activeLeader.Id, participant1.Id);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (
                await client.PostAsJsonAsync(
                    "/api/v1/admin/sessions/1/cancel",
                    new { reason = "x" }
                )
            ).StatusCode
        );

        // 1. Crear programación con disertante interno como CAE
        Authenticate("ADULT_RESOURCES_COORDINATOR", activeLeader.Id, activeLeader.PersonId);
        using var createResp = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = 10,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facilityA.Id,
                        instructor = new { type = "INTERNAL", userId = activeLeader.Id },
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = (await createResp.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        Assert.Equal("INTERNAL", created.Instructor?.Type);

        // 2. Editar antes del fin cambiando a disertante externo
        var adminSessions = (
            await client.GetFromJsonAsync<AdminModuleSessionDto[]>(ListModuleSessionsUrl)
        )!;
        var blockId = Assert.Single(Assert.Single(adminSessions).Schedules).Id;

        using var updateResp = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new
            {
                capacity = 15,
                isRegistrationOpen = true,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        id = blockId,
                        partNumber = 1,
                        sessionDate = "2026-12-06",
                        startTime = "09:00:00",
                        endTime = "13:00:00",
                        modality = "IN_PERSON",
                        facilityId = facilityB.Id,
                        instructor = new
                        {
                            type = "EXTERNAL",
                            externalName = "Dra. Elena Morales",
                            externalPhone = "70712345",
                            externalInstitution = "Cruz Roja",
                        },
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        // 3. Cancelar con motivo explícito como ADMIN
        Authenticate("ADMIN", activeLeader.Id, activeLeader.PersonId);
        using var cancelResp = await client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}/cancel",
            new { reason = "Clima adverso" }
        );
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
        var cancelled = (await cancelResp.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!;
        Assert.Equal("CANCELLED", cancelled.Status);
        Assert.False(cancelled.IsRegistrationOpen);
        Assert.False(cancelled.IsEditable);

        // Historial persistido en BD (PLANNED inicial + CANCELLED)
        var history = await db
            .TrainingModuleSessionStatusHistories.AsNoTracking()
            .Include(h => h.Status)
            .SingleAsync(h =>
                h.TrainingModuleSessionId == created.Id && h.Status.Code == "CANCELLED"
            );
        Assert.Equal("CANCELLED", history.Status.Code);
        Assert.Equal(activeLeader.Id, history.ChangedByUserId);
        Assert.Equal("Clima adverso", history.Reason);

        // Calendario refleja CANCELLED
        client.DefaultRequestHeaders.Authorization = null;
        var calendar = (await client.GetFromJsonAsync<CalendarSessionDto[]>(CalendarUrl))!;
        var calItem = Assert.Single(calendar, item => item.Id == created.Id);
        Assert.Equal("CANCELLED", calItem.Status);

        // Bloquea nuevas inscripciones -> 409
        Authenticate("SCOUT_LEADER", activeLeader.Id, participant1.Id);
        using var enrollResp = await client.PostAsync(
            $"/api/v1/calendar/sessions/{created.Id}/enrollments",
            null
        );
        Assert.Equal(HttpStatusCode.Conflict, enrollResp.StatusCode);

        // Bloquea futuras ediciones y re-cancelación -> 409
        Authenticate("ADMIN", activeLeader.Id);
        Assert.Equal(
            HttpStatusCode.Conflict,
            (
                await client.PutAsJsonAsync(
                    $"/api/v1/admin/sessions/{created.Id}",
                    new
                    {
                        capacity = 20,
                        instructor = TestInstructor.Common,
                        schedules = new[]
                        {
                            new
                            {
                                id = blockId,
                                partNumber = 1,
                                sessionDate = "2026-12-08",
                                startTime = "09:00:00",
                                endTime = "13:00:00",
                                modality = "IN_PERSON",
                            },
                        },
                    }
                )
            ).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.Conflict,
            (
                await client.PostAsJsonAsync(
                    $"/api/v1/admin/sessions/{created.Id}/cancel",
                    new { reason = "Segundo intento" }
                )
            ).StatusCode
        );
    }

    [Fact]
    public async Task CancelSession_AllowsEmptyBodyWithoutUserId_AndRejectsFinishedSessionWith409()
    {
        Authenticate("DISTRICT_SECRETARY");
        using var createResp = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = 5,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-04",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                    },
                },
            }
        );
        var s1 = (await createResp.Content.ReadFromJsonAsync<CalendarSessionDto>())!;

        using var emptyCancelResp = await client.PostAsync(
            $"/api/v1/admin/sessions/{s1.Id}/cancel",
            null
        );
        Assert.Equal(HttpStatusCode.OK, emptyCancelResp.StatusCode);
        var cancelled = (await emptyCancelResp.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!;
        Assert.Equal("CANCELLED", cancelled.Status);

        var history = await db
            .TrainingModuleSessionStatusHistories.AsNoTracking()
            .SingleAsync(h => h.TrainingModuleSessionId == s1.Id && h.Status.Code == "CANCELLED");
        Assert.Null(history.ChangedByUserId);
        Assert.Null(history.Reason);

        // Segunda sesión que ya finalizó cuando avanza el reloj -> 409
        using var createResp2 = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = 5,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-02",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                    },
                },
            }
        );
        var s2 = (await createResp2.Content.ReadFromJsonAsync<CalendarSessionDto>())!;

        clock.UtcNow = new DateTimeOffset(2026, 12, 2, 16, 30, 0, TimeSpan.Zero);
        using var cancelAfterEndResp = await client.PostAsync(
            $"/api/v1/admin/sessions/{s2.Id}/cancel",
            null
        );
        Assert.Equal(HttpStatusCode.Conflict, cancelAfterEndResp.StatusCode);
    }

    [Fact]
    public async Task PutSession_LimitsCapacityToTheSmallestPlace_AndProjectsDistinctBlockLocations()
    {
        // DISTRICT_SECRETARY crea sesión en facilityA (tope 25) con cupo 20
        Authenticate("DISTRICT_SECRETARY");
        using var createResp = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = 20,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        partNumber = 1,
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facilityA.Id,
                        customLocation = "Salón 1",
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = (await createResp.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        var adminSessions = (
            await client.GetFromJsonAsync<AdminModuleSessionDto[]>(ListModuleSessionsUrl)
        )!;
        var blockId = Assert.Single(Assert.Single(adminSessions).Schedules).Id;

        // Nadie puede superar la capacidad del lugar ni quitar el límite
        using var raiseResp = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new
            {
                capacity = 30,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        id = blockId,
                        partNumber = 1,
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facilityA.Id,
                        customLocation = "Salón 1",
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.BadRequest, raiseResp.StatusCode);

        using var unlimitedResp = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new
            {
                capacity = (int?)null,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        id = blockId,
                        partNumber = 1,
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facilityA.Id,
                        customLocation = "Salón 1",
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.BadRequest, unlimitedResp.StatusCode);

        // Con dos lugares manda el más pequeño (facilityA, 25)
        Authenticate("ADULT_RESOURCES_COORDINATOR");
        using var aboveSmallestResp = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new
            {
                capacity = 26,
                instructor = TestInstructor.Common,
                schedules = new object[]
                {
                    new
                    {
                        id = blockId,
                        partNumber = 1,
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facilityA.Id,
                        customLocation = "Salón 1",
                    },
                    new
                    {
                        partNumber = 2,
                        sessionDate = "2026-12-06",
                        startTime = "14:00:00",
                        endTime = "18:00:00",
                        modality = "IN_PERSON",
                        facilityId = facilityB.Id,
                        customLocation = "Patio",
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.BadRequest, aboveSmallestResp.StatusCode);

        using var caeResp = await client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{created.Id}",
            new
            {
                capacity = 25,
                instructor = TestInstructor.Common,
                schedules = new object[]
                {
                    new
                    {
                        id = blockId,
                        partNumber = 1,
                        sessionDate = "2026-12-05",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facilityA.Id,
                        customLocation = "Salón 1",
                    },
                    new
                    {
                        partNumber = 2,
                        sessionDate = "2026-12-06",
                        startTime = "14:00:00",
                        endTime = "18:00:00",
                        modality = "IN_PERSON",
                        facilityId = facilityB.Id,
                        customLocation = "Patio",
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.OK, caeResp.StatusCode);
        var updated = (await caeResp.Content.ReadFromJsonAsync<AdminModuleSessionDto>())!;
        Assert.Equal(25, updated.Capacity);
        Assert.Equal(2, updated.Schedules.Count);

        client.DefaultRequestHeaders.Authorization = null;
        var calendar = (await client.GetFromJsonAsync<CalendarSessionDto[]>(CalendarUrl))!;
        var calItem = Assert.Single(calendar, item => item.Id == created.Id);
        Assert.Equal("Casa Distrital · Salón 1 · Campo Escuela · Patio", calItem.Location);
    }

    private void Authenticate(string role, long? userId = null, long? personId = null)
    {
        var claims = new List<Claim> { new("roles", role) };
        if (userId is long id)
            claims.Add(new Claim("sub", id.ToString()));
        if (personId is long pid)
            claims.Add(new Claim("personId", pid.ToString()));

        var token = new JwtSecurityToken(
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            new JwtSecurityTokenHandler().WriteToken(token)
        );
    }

    private sealed class MutableClock(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => UtcNow;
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
