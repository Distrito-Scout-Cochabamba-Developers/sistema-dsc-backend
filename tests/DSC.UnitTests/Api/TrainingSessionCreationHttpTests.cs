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
    private const string ListFacilitiesUrl = "/api/v1/admin/facilities";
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
    public async Task ListFacilities_ReturnsActiveFacilitiesForAuthorizedRoles(string role)
    {
        var hallType = new FacilityType { Code = "HALL", Name = "Salón" };
        db.FacilityTypes.Add(hallType);
        db.Facilities.AddRange(
            new Facility
            {
                FacilityType = hallType,
                Code = "CASA",
                Name = "Casa Distrital",
                PhysicalAddress = "Av. Heroínas",
                Capacity = 20,
                IsActive = true,
            },
            new Facility
            {
                FacilityType = hallType,
                Code = "OLD",
                Name = "Sede Inactiva",
                Capacity = 10,
                IsActive = false,
            }
        );
        await db.SaveChangesAsync();

        Authenticate(role, userId: operatorUserId);
        var response = await client.GetAsync(ListFacilitiesUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var facilities = (await response.Content.ReadFromJsonAsync<FacilityDto[]>())!;
        var active = Assert.Single(facilities);
        Assert.Equal("Casa Distrital", active.Name);
        Assert.Equal((short)20, active.Capacity);
    }

    [Fact]
    public async Task ListFacilities_RejectsUnauthorizedRoleWith403()
    {
        Authenticate("SCOUT_LEADER", userId: operatorUserId);
        var response = await client.GetAsync(ListFacilitiesUrl);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("ADMIN")]
    [InlineData("ADULT_RESOURCES_COORDINATOR")]
    public async Task AdminAndCae_CanOverrideFacilityCapacityAndSetUnlimited(string role)
    {
        var hallType = new FacilityType { Code = "HALL", Name = "Salón" };
        var facility = new Facility
        {
            FacilityType = hallType,
            Code = "CASA",
            Name = "Casa Distrital",
            Capacity = 20,
            IsActive = true,
        };
        db.Facilities.Add(facility);
        await db.SaveChangesAsync();

        Authenticate(role, userId: operatorUserId);

        using var expanded = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = 45,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-06",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facility.Id,
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.Created, expanded.StatusCode);
        var expandedDto = (await expanded.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        Assert.Equal(45, expandedDto.Capacity);
        Assert.Equal("Casa Distrital", expandedDto.Location);

        using var unlimited = await client.PostAsJsonAsync(
            CreateSessionUrl,
            new
            {
                capacity = (int?)null,
                instructor = TestInstructor.Common,
                schedules = new[]
                {
                    new
                    {
                        sessionDate = "2026-12-07",
                        startTime = "08:30:00",
                        endTime = "12:30:00",
                        modality = "IN_PERSON",
                        facilityId = facility.Id,
                    },
                },
            }
        );
        Assert.Equal(HttpStatusCode.Created, unlimited.StatusCode);
        var unlimitedDto = (await unlimited.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        Assert.Null(unlimitedDto.Capacity);
        Assert.Null(unlimitedDto.RemainingSeats);
    }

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
