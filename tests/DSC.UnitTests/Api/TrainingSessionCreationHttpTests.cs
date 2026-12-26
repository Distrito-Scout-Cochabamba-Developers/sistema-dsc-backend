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

[Collection("Training requirements PostgreSQL 3")]
public class TrainingSessionCreationHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const string CreateSessionUrl = "/api/v1/admin/modules/1/sessions";
    private const string ListModulesUrl = "/api/v1/admin/modules";
    private const string ListLinesUrl = "/api/v1/admin/training-lines";
    private const string FacilitiesUrl = "/api/v1/admin/facilities";
    private const string CalendarSessionsUrl = "/api/v1/calendar/sessions";
    private const string CreateModuleUrl = "/api/v1/admin/modules";
    private static readonly SymmetricSecurityKey Key = new(new byte[32]);

    private RequirementsPostgres.DatabaseLease dbLease = null!;

    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;
    private long operatorUserId;
    private readonly FixedClock clock = new(
        new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero)
    ); // 10:00 -04:00

    public async Task InitializeAsync()
    {
        dbLease = await postgres.CreateDatabase();
        db = dbLease.Context;
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        var activePersonStatus = await db.PersonStatuses.SingleAsync(x => x.Code == "ACTIVE");
        var activeUserStatus = await db.UserStatuses.SingleAsync(x => x.Code == "ACTIVE");
        var user = new User
        {
            Username = "cae.test",
            Email = "cae.test@example.test",
            UserStatus = activeUserStatus,
            Person = new Person
            {
                IdCard = "88112233",
                FirstName = "Daniel",
                FirstLastName = "Vargas",
                PersonStatus = activePersonStatus,
            },
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        operatorUserId = user.Id;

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
    [InlineData("ADMIN")]
    [InlineData("DISTRICT_SECRETARY")]
    [InlineData("ADULT_RESOURCES_COORDINATOR")]
    public async Task AuthorizedRoles_CanOpenCatalogAndScheduleSessionInPlannedStatus(string role)
    {
        Authenticate(role, userId: operatorUserId);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(ListModulesUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(ListLinesUrl)).StatusCode);

        using var response = await client.PostAsJsonAsync(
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
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        Assert.Equal("SCHEDULED", dto.Status);

        var history = await db
            .TrainingModuleSessionStatusHistories.Include(h => h.Status)
            .SingleAsync(h => h.TrainingModuleSessionId == dto.Id);
        Assert.Equal("PLANNED", history.Status.Code);
        Assert.Equal(operatorUserId, history.ChangedByUserId);
    }

    [Theory]
    [InlineData("BRANCH_COMMISSIONER")]
    [InlineData("SCOUT_LEADER")]
    [InlineData("YOUTH_PROGRAM_COORDINATOR")]
    [InlineData("DISTRICT_DIRECTOR")]
    public async Task UnauthorizedRoles_ReceiveForbiddenWhenSchedulingSession(string role)
    {
        Authenticate(role);
        using var response = await client.PostAsJsonAsync(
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
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdultResourcesCoordinator_CannotMutateCatalogModules()
    {
        Authenticate("ADULT_RESOURCES_COORDINATOR", userId: operatorUserId);

        using var createModule = await client.PostAsJsonAsync(
            CreateModuleUrl,
            new
            {
                name = "Módulo no autorizado",
                description = "",
                trainingLineCodes = new[] { "AE" },
            }
        );

        Assert.Equal(HttpStatusCode.Forbidden, createModule.StatusCode);
    }

    [Fact]
    public async Task PastDateTimeInBolivia_Returns400ProblemDetails()
    {
        Authenticate("ADULT_RESOURCES_COORDINATOR", userId: operatorUserId);

        using var response = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-01",
                        startTime = "09:30:00",
                        endTime = "12:00:00",
                        modality = "IN_PERSON",
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Contains("pasada", problem?.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("ADMIN")]
    [InlineData("DISTRICT_SECRETARY")]
    [InlineData("ADULT_RESOURCES_COORDINATOR")]
    public async Task Facilities_CanBeManagedByWhoeverSchedules(string role)
    {
        Authenticate(role, userId: operatorUserId);

        var created = await CreateFacility("  Casa   Distrital ", 20);
        Assert.Equal("Casa Distrital", created.Name);
        Assert.False(created.IsUsed);

        var deactivated = await UpdateFacility(created.Id, "Casa Distrital", 30, isActive: false);
        Assert.False(deactivated.IsActive);
        Assert.Equal((short)30, deactivated.Capacity);
        Assert.Empty((await client.GetFromJsonAsync<FacilityDto[]>(FacilitiesUrl))!);
        Assert.Single(
            (await client.GetFromJsonAsync<FacilityDto[]>($"{FacilitiesUrl}?includeInactive=true"))!
        );

        using var deleted = await client.DeleteAsync($"{FacilitiesUrl}/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var missing = await client.DeleteAsync($"{FacilitiesUrl}/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Facilities_RejectUnauthorizedRoleWith403()
    {
        Authenticate("SCOUT_LEADER", userId: operatorUserId);
        using var list = await client.GetAsync(FacilitiesUrl);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        using var create = await client.PostAsJsonAsync(FacilitiesUrl, new { name = "Parque" });
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Theory]
    [InlineData("", null, HttpStatusCode.BadRequest)]
    [InlineData("Parque", 0, HttpStatusCode.BadRequest)]
    [InlineData("Parque", 40000, HttpStatusCode.BadRequest)]
    [InlineData("SALÓN  peña", null, HttpStatusCode.Conflict)]
    [InlineData("salon pena", null, HttpStatusCode.Conflict)]
    public async Task CreateFacility_RejectsInvalidOrRepeatedPlaces(
        string name,
        int? capacity,
        HttpStatusCode expected
    )
    {
        Authenticate("DISTRICT_SECRETARY", userId: operatorUserId);
        var existing = await CreateFacility("Salón Peña", null);
        await UpdateFacility(existing.Id, "Salón Peña", null, isActive: false);

        using var response = await client.PostAsJsonAsync(FacilitiesUrl, new { name, capacity });

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("ADMIN")]
    [InlineData("DISTRICT_SECRETARY")]
    [InlineData("ADULT_RESOURCES_COORDINATOR")]
    public async Task PlaceCapacity_LimitsEveryRole(string role)
    {
        Authenticate(role, userId: operatorUserId);
        var place = await CreateFacility("Casa Distrital", 20);

        using var above = await Schedule(place.Id, 21);
        Assert.Equal(HttpStatusCode.BadRequest, above.StatusCode);
        using var unlimited = await Schedule(place.Id, null);
        Assert.Equal(HttpStatusCode.BadRequest, unlimited.StatusCode);

        using var smaller = await Schedule(place.Id, 10);
        Assert.Equal(HttpStatusCode.Created, smaller.StatusCode);
        Assert.Equal(10, (await smaller.Content.ReadFromJsonAsync<CalendarSessionDto>())!.Capacity);
    }

    [Fact]
    public async Task UsedPlace_KeepsItsHistoryAndWarnsWhenItsCapacityShrinks()
    {
        Authenticate("DISTRICT_SECRETARY", userId: operatorUserId);
        var place = await CreateFacility("Casa Distrital", 40);
        using var scheduled = await Schedule(place.Id, 30);
        var session = (await scheduled.Content.ReadFromJsonAsync<CalendarSessionDto>())!;

        using var deleted = await client.DeleteAsync($"{FacilitiesUrl}/{place.Id}");
        Assert.Equal(HttpStatusCode.Conflict, deleted.StatusCode);

        var shrunk = await UpdateFacility(place.Id, "Casa Distrital", 20, isActive: false);
        Assert.True(shrunk.IsUsed);
        var exceeding = Assert.Single(shrunk.ExceedingSessions);
        Assert.Equal((session.Id, 30), (exceeding.Id, exceeding.Capacity));

        // Desactivado no se ofrece para programaciones nuevas...
        using var rejected = await Schedule(place.Id, 10);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        // ...pero la existente se puede editar mientras no cambie su cupo ni su lugar.
        using var sameCapacity = await Reschedule(session.Id, place.Id, 30);
        Assert.Equal(HttpStatusCode.OK, sameCapacity.StatusCode);
        using var otherCapacity = await Reschedule(session.Id, place.Id, 25);
        Assert.Equal(HttpStatusCode.BadRequest, otherCapacity.StatusCode);
        using var withinLimit = await Reschedule(session.Id, place.Id, 20);
        Assert.Equal(HttpStatusCode.OK, withinLimit.StatusCode);
    }

    [Fact]
    public async Task SessionLocation_IsPendingWithoutPlaceAndVirtualSessionsTakeNone()
    {
        Authenticate("DISTRICT_SECRETARY", userId: operatorUserId);
        using var pending = await Schedule(facilityId: null, capacity: null);
        Assert.Equal(
            "Lugar por confirmar",
            (await pending.Content.ReadFromJsonAsync<CalendarSessionDto>())!.Location
        );

        var place = await CreateFacility("Casa Distrital", null);
        using var virtualWithPlace = await Schedule(place.Id, null, "VIRTUAL");
        Assert.Equal(HttpStatusCode.BadRequest, virtualWithPlace.StatusCode);
        using var virtualOnly = await Schedule(null, null, "VIRTUAL");
        Assert.Null((await virtualOnly.Content.ReadFromJsonAsync<CalendarSessionDto>())!.Location);
    }

    private async Task<FacilityDto> CreateFacility(string name, int? capacity)
    {
        using var response = await client.PostAsJsonAsync(FacilitiesUrl, new { name, capacity });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<FacilityDto>())!;
    }

    private async Task<UpdatedFacilityDto> UpdateFacility(
        long id,
        string name,
        int? capacity,
        bool isActive
    )
    {
        using var response = await client.PutAsJsonAsync(
            $"{FacilitiesUrl}/{id}",
            new
            {
                name,
                capacity,
                isActive,
            }
        );
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<UpdatedFacilityDto>())!;
    }

    private static object SessionBody(long? facilityId, int? capacity, string modality) =>
        new
        {
            capacity,
            instructor = TestInstructor.Common,
            schedules = new[]
            {
                new
                {
                    sessionDate = "2026-12-06",
                    startTime = "08:30:00",
                    endTime = "12:30:00",
                    modality,
                    facilityId,
                },
            },
        };

    private Task<HttpResponseMessage> Schedule(
        long? facilityId,
        int? capacity,
        string modality = "IN_PERSON"
    ) => client.PostAsJsonAsync(CreateSessionUrl, SessionBody(facilityId, capacity, modality));

    private Task<HttpResponseMessage> Reschedule(long id, long facilityId, int capacity) =>
        client.PutAsJsonAsync(
            $"/api/v1/admin/sessions/{id}",
            SessionBody(facilityId, capacity, "IN_PERSON")
        );

    [Fact]
    public async Task Secretariat_CanScheduleWithCustomLocationAndUnlimitedCapacity()
    {
        Authenticate("DISTRICT_SECRETARY", userId: operatorUserId);

        using var response = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = (int?)null,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-08",
                        startTime = "19:00:00",
                        endTime = "21:00:00",
                        modality = "IN_PERSON",
                        customLocation = "https://meet.google.com/dsc-cbba",
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        Assert.Equal("https://meet.google.com/dsc-cbba", created.Location);
        Assert.Null(created.Capacity);

        client.DefaultRequestHeaders.Authorization = null;
        var calendar = (await client.GetFromJsonAsync<CalendarSessionDto[]>(CalendarSessionsUrl))!;
        var published = Assert.Single(calendar, item => item.Id == created.Id);
        Assert.Equal("https://meet.google.com/dsc-cbba", published.Location);
        Assert.Null(published.Capacity);
    }

    [Fact]
    public async Task NullSession_IsRejectedOnlyAfterTheProblemsThatPrecedeIt()
    {
        Authenticate("ADMIN", userId: operatorUserId);
        var past = new
        {
            sessionDate = "2026-11-30",
            startTime = "09:00",
            endTime = "10:00",
            modality = "IN_PERSON",
        };

        async Task<string?> RejectedDetailAsync(params object?[] schedules)
        {
            using var response = await client.PostAsJsonAsync(
                CreateSessionUrl,
                new { instructor = TestInstructor.Common, schedules }
            );
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail;
        }

        var pastDetail = await RejectedDetailAsync(past);
        var nullDetail = await RejectedDetailAsync([null]);

        Assert.NotEqual(pastDetail, nullDetail);
        Assert.Equal(pastDetail, await RejectedDetailAsync(past, null));
        Assert.Equal(nullDetail, await RejectedDetailAsync(null, past));
    }

    [Fact]
    public async Task CustomLocationExceeding200Chars_Returns400ProblemDetails()
    {
        Authenticate("ADMIN", userId: operatorUserId);

        using var response = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-08",
                        startTime = "19:00:00",
                        endTime = "21:00:00",
                        modality = "IN_PERSON",
                        customLocation = new string('x', 201),
                    },
                },
            }
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Contains("200", problem?.Detail);
    }

    private void Authenticate(string role, long? userId = null)
    {
        var claims = new List<Claim> { new("roles", role) };
        if (userId is long id)
            claims.Add(new Claim("sub", id.ToString()));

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
