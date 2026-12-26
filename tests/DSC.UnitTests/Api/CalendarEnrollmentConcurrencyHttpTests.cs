using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using DSC.Api;
using DSC.Api.Controllers;
using DSC.Api.Conventions;
using DSC.Api.Middlewares;
using DSC.Application;
using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Infrastructure;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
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

/// <summary>
/// Competencia real por el último cupo con conexiones independientes sobre PostgreSQL efímero.
/// El contrato HTTP de autoservicio (201/409 y DTO) no cambia.
/// </summary>
[Collection("Training requirements PostgreSQL 4")]
public class CalendarEnrollmentConcurrencyHttpTests(RequirementsPostgres postgres) : IAsyncLifetime
{
    private const string Calendar = "/api/v1/calendar/sessions";
    private static readonly SymmetricSecurityKey Key = new(new byte[32]);

    private RequirementsPostgres.DatabaseLease dbLease = null!;

    private ScoutDbContext db = null!;
    private WebApplication app = null!;
    private HttpClient client = null!;
    private TrainingModule module = null!;
    private TrainingModuleSessionStatus open = null!;
    private TrainingModuleSessionStatus cancelled = null!;
    private TrainingModuleSessionStatus closed = null!;
    private PersonStatus personStatus = null!;
    private EnrollmentSource source = null!;
    private UserStatus userStatus = null!;
    private readonly Dictionary<long, long> userIds = [];
    private readonly CapturedLogs logs = new();

    [Fact]
    public async Task NewLeaderAndEnrollmentAreCreatedTogether()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var secretary = await CreatePersonAsync("9100099", "Secretaria");
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/secretariat/participants/sessions/{session.Id}/enrollments"
        )
        {
            Content = JsonContent.Create(
                new
                {
                    ci = "9100098",
                    firstName = "Ana",
                    lastName = "Prueba",
                    phone = "70000000",
                    email = "ana@example.test",
                }
            ),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var person = await db
            .Persons.Include(p => p.ScoutLeader)
            .SingleAsync(p => p.IdCard == "9100098");
        Assert.NotNull(person.ScoutLeader);
        Assert.True(await db.TrainingModuleEnrollments.AnyAsync(e => e.PersonId == person.Id));
        var entry = await db
            .TrainingModuleEnrollments.Include(e => e.EnrollmentSource)
            .SingleAsync(e => e.PersonId == person.Id);
        Assert.Equal("SECRETARIAT", entry.EnrollmentSource.Code);
        Assert.Equal(userIds[secretary.Id], entry.RegisteredByUserId);
        Assert.Equal(2, await db.PersonContactMechanisms.CountAsync(c => c.PersonId == person.Id));
        // AB#161: la cuenta queda pendiente de activación (sin contraseña) y nunca activa.
        var account = await db
            .Users.Include(u => u.UserStatus)
            .SingleAsync(u => u.PersonId == person.Id);
        Assert.Equal("PENDING_VERIFICATION", account.UserStatus.Code);
        Assert.Equal("", account.Password);
    }

    [Fact]
    public async Task ExistingLeaderCannotBeEnrolledWhenCiIsAmbiguous()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var leader = await CreatePersonAsync("9100097", "Dirigente");
        var secretary = await CreatePersonAsync("9100096", "Secretaria");
        var duplicate = await CreatePersonAsync("9100095", "Otra");
        duplicate.IdCard = leader.IdCard;
        duplicate.IdCardExtension = "CB";
        db.ScoutLeaders.Add(new ScoutLeader { PersonId = leader.Id });
        await db.SaveChangesAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/secretariat/participants/{leader.Id}/sessions/{session.Id}/enrollments"
        )
        {
            Content = JsonContent.Create(new { ci = leader.IdCard }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(await db.TrainingModuleEnrollments.AnyAsync(e => e.PersonId == leader.Id));
    }

    [Fact]
    public async Task LosingLastSeatRollsBackNewLeader()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var existing = await CreatePersonAsync("9100081", "Existente");
        var secretary = await CreatePersonAsync("9100082", "Secretaria");
        using var enrolled = await client.SendAsync(EnrollRequest(session.Id, existing));
        Assert.Equal(HttpStatusCode.Created, enrolled.StatusCode);
        using var request = NewLeaderRequest(session.Id, secretary, "9100083");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(await db.Persons.AnyAsync(p => p.IdCard == "9100083"));
    }

    [Fact]
    public async Task NewLeaderLosesLastSeatWhileCompetingWithSelfService()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var existing = await CreatePersonAsync("9100051", "Existente");
        var secretary = await CreatePersonAsync("9100052", "Secretaria");
        await using var competing = postgres.Open(db.Database.GetConnectionString()!);
        await using var transaction = await competing.Database.BeginTransactionAsync();
        await new DSC.Infrastructure.Persistence.Repositories.TrainingModuleSessionRepository(
            competing
        ).EnrollAsync(
            new(session.Id, existing.Id, "AUTHENTICATED_USER", "Usuario autenticado", null)
        );
        using var request = NewLeaderRequest(session.Id, secretary, "9100053");
        var pending = client.SendAsync(request);
        await Task.Delay(250);
        Assert.False(pending.IsCompleted);
        await transaction.CommitAsync();
        using var response = await pending;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(await db.Persons.AnyAsync(p => p.IdCard == "9100053"));
        Assert.Equal(
            1,
            await db.TrainingModuleEnrollments.CountAsync(e =>
                e.TrainingModuleSessionId == session.Id
            )
        );
    }

    [Fact]
    public async Task DatabaseRejectsSecondPersonWithSameCiAndNoExtension()
    {
        await CreatePersonAsync("9100051", "Primera");
        await using var other = postgres.Open(db.Database.GetConnectionString()!);
        var repository = new ScoutLeaderRepository(other);
        var duplicate = new Person
        {
            IdCard = "9100051",
            FirstName = "Segunda",
            FirstLastName = "Prueba",
            PersonStatusId = personStatus.Id,
        };
        await Assert.ThrowsAsync<PersonCiConflictException>(() =>
            repository.AddAsync(duplicate, CancellationToken.None)
        );
        Assert.Equal(1, await db.Persons.CountAsync(p => p.IdCard == "9100051"));
    }

    [Fact]
    public async Task NewLeaderCannotBeCreatedForAmbiguousCi()
    {
        var session = await CreateSessionAsync(capacity: 2);
        var first = await CreatePersonAsync("9100061", "Una");
        var second = await CreatePersonAsync("9100062", "Otra");
        second.IdCard = first.IdCard;
        second.IdCardExtension = "CB";
        await db.SaveChangesAsync();
        var secretary = await CreatePersonAsync("9100063", "Secretaria");
        using var request = NewLeaderRequest(session.Id, secretary, first.IdCard);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(2, await db.Persons.CountAsync(p => p.IdCard == first.IdCard));
        Assert.False(
            await db.TrainingModuleEnrollments.AnyAsync(e =>
                e.TrainingModuleSessionId == session.Id
            )
        );
    }

    [Fact]
    public async Task ConcurrentCreationWithSameCiCreatesAtMostOnePerson()
    {
        var session = await CreateSessionAsync(capacity: 2);
        var secretary = await CreatePersonAsync("9100071", "Secretaria");
        using var first = NewLeaderRequest(session.Id, secretary, "9100072");
        using var second = NewLeaderRequest(session.Id, secretary, "9100072");
        var responses = await Task.WhenAll(client.SendAsync(first), client.SendAsync(second));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await db.Persons.CountAsync(p => p.IdCard == "9100072"));
        foreach (var response in responses)
            response.Dispose();
    }

    private HttpRequestMessage NewLeaderRequest(long sessionId, Person secretary, string ci)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/secretariat/participants/sessions/{sessionId}/enrollments"
        )
        {
            Content = JsonContent.Create(
                new
                {
                    ci,
                    firstName = "Ana",
                    lastName = "Prueba",
                    phone = "70000000",
                    email = "ana@example.test",
                }
            ),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );
        return request;
    }

    public async Task InitializeAsync()
    {
        dbLease = await postgres.CreateDatabase();
        db = dbLease.Context;
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();

        open = new TrainingModuleSessionStatus { Code = "OPEN", Name = "Abierta" };
        cancelled = new TrainingModuleSessionStatus { Code = "CANCELLED", Name = "Cancelada" };
        closed = new TrainingModuleSessionStatus { Code = "CLOSED", Name = "Cerrada" };
        personStatus = await db.PersonStatuses.SingleAsync(x => x.Code == "ACTIVE");
        userStatus = await db.UserStatuses.SingleAsync(status => status.Code == "ACTIVE");
        source = new EnrollmentSource { Code = "AUTHENTICATED_USER", Name = "Usuario autenticado" };
        db.TrainingModuleSessionStatuses.AddRange(open, cancelled, closed);
        db.EnrollmentSources.Add(source);
        await db.SaveChangesAsync();
        module = await db.TrainingModules.FirstAsync();
        db.ChangeTracker.Clear();

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);
        builder
            .Services.AddControllers(options =>
                options.Conventions.Add(new GlobalRoutePrefixConvention(new RouteAttribute("api")))
            )
            .AddApplicationPart(typeof(CalendarController).Assembly);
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
    public async Task ExistingRoverWithoutAccountCanBeEnrolled()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var secretary = await CreatePersonAsync("9876001", "Secretaria");
        var rover = new Person
        {
            IdCard = "9876002",
            FirstName = "Rover",
            FirstLastName = "Prueba",
            PersonStatusId = personStatus.Id,
            FormationCondition = "ROVER",
        };
        db.Persons.Add(rover);
        await db.SaveChangesAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/secretariat/participants/{rover.Id}/sessions/{session.Id}/enrollments"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False(await db.Users.AnyAsync(u => u.PersonId == rover.Id));
        Assert.Equal(
            "ROVER",
            (
                await db.TrainingModuleEnrollments.SingleAsync(e => e.PersonId == rover.Id)
            ).FormationCondition
        );
    }

    [Fact]
    public async Task UnknownConditionCannotBeInferredFromAccountOrLeader()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var secretary = await CreatePersonAsync("9876091", "Secretaria");
        var person = await CreatePersonAsync("9876092", "Dirigente");
        db.ScoutLeaders.Add(new ScoutLeader { PersonId = person.Id });
        await db.SaveChangesAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/secretariat/participants/{person.Id}/sessions/{session.Id}/enrollments"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await db.TrainingModuleEnrollments.AnyAsync(e => e.PersonId == person.Id));
    }

    [Fact]
    public async Task ConcurrentAccountCreationDoesNotChangeRoverCondition()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var secretary = await CreatePersonAsync("9876021", "Secretaria");
        var rover = new Person
        {
            IdCard = "9876022",
            FirstName = "Rover",
            FirstLastName = "Prueba",
            PersonStatusId = personStatus.Id,
            FormationCondition = "ROVER",
        };
        db.Persons.Add(rover);
        await db.SaveChangesAsync();
        await using var writer = postgres.Open(db.Database.GetConnectionString()!);
        await using var transaction = await writer.Database.BeginTransactionAsync();
        writer.Users.Add(
            new User
            {
                PersonId = rover.Id,
                UserStatusId = userStatus.Id,
                Username = "rover-ficticio",
                Email = "rover@example.test",
                Password = "ficticia",
            }
        );
        await writer.SaveChangesAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/secretariat/participants/{rover.Id}/sessions/{session.Id}/enrollments"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );
        var pending = client.SendAsync(request);
        await db.AssertBlockedByAsync(writer);
        Assert.False(pending.IsCompleted);
        await transaction.CommitAsync();
        using var response = await pending;
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(
            "ROVER",
            (
                await db.TrainingModuleEnrollments.SingleAsync(e => e.PersonId == rover.Id)
            ).FormationCondition
        );
    }

    [Fact]
    public async Task RoverConfirmationBlocksConcurrentAccountUntilCommit()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var secretary = await CreatePersonAsync("9876031", "Secretaria");
        var rover = new Person
        {
            IdCard = "9876032",
            FirstName = "Rover",
            FirstLastName = "Prueba",
            PersonStatusId = personStatus.Id,
            FormationCondition = "ROVER",
        };
        db.Persons.Add(rover);
        await db.SaveChangesAsync();

        await using var enrollmentDb = postgres.Open(db.Database.GetConnectionString()!);
        await using var transaction = await enrollmentDb.Database.BeginTransactionAsync();
        var handler = new EnrollParticipantInSessionCommandHandler(
            new TrainingModuleSessionRepository(enrollmentDb),
            new UnitOfWork(enrollmentDb)
        );
        await handler.HandleAsync(
            new(
                session.Id,
                rover.Id,
                "SECRETARIAT",
                "Inscripción asistida por Secretaría",
                userIds[secretary.Id]
            )
        );

        await using var writer = postgres.Open(db.Database.GetConnectionString()!);
        writer.Users.Add(
            new User
            {
                PersonId = rover.Id,
                UserStatusId = userStatus.Id,
                Username = "rover-otro",
                Email = "otro@example.test",
                Password = "ficticia",
            }
        );
        var pending = writer.SaveChangesAsync();
        await db.AssertBlockedByAsync(enrollmentDb);
        Assert.False(pending.IsCompleted);
        Assert.False(await db.Users.AnyAsync(u => u.PersonId == rover.Id));
        await transaction.CommitAsync();
        await pending;
        Assert.True(
            await db.TrainingModuleEnrollments.AnyAsync(e =>
                e.PersonId == rover.Id && e.FormationCondition == "ROVER"
            )
        );
        Assert.True(await db.Users.AnyAsync(u => u.PersonId == rover.Id));
    }

    [Fact]
    public async Task AssistedConfirmationDoesNotExposePersonalDataInResponseOrLogs()
    {
        const string ci = "9876543";
        const string phone = "76543210";
        var session = await CreateSessionAsync(capacity: 1);
        var leader = await CreatePersonAsync(ci, "Dirigente");
        leader.FormationCondition = "LEADER";
        var secretary = await CreatePersonAsync("9876544", "Secretaria");
        db.ScoutLeaders.Add(new ScoutLeader { PersonId = leader.Id });
        db.Add(
            new PersonContactMechanism
            {
                PersonId = leader.Id,
                ContactMechanismType = new() { Code = "TEST_PHONE", Name = "Teléfono ficticio" },
                ContactPurposeType = new() { Code = "TEST_PERSONAL", Name = "Personal ficticio" },
                ContactValue = phone,
            }
        );
        await db.SaveChangesAsync();
        var url = $"/api/v1/secretariat/participants/{leader.Id}/sessions/{session.Id}/enrollments";
        Assert.DoesNotContain(ci, url);
        Assert.DoesNotContain(phone, url);
        async Task<HttpResponseMessage> Confirm()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(new { ci }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                Token(secretary, "DISTRICT_SECRETARY")
            );
            return await client.SendAsync(request);
        }
        using var success = await Confirm();
        Assert.Equal(HttpStatusCode.Created, success.StatusCode);
        var successBody = await success.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(successBody);
        Assert.Equal(
            new[] { "enrollmentId" },
            json.RootElement.EnumerateObject().Select(p => p.Name).ToArray()
        );
        using var duplicate = await Confirm();
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var conflictBody = await duplicate.Content.ReadAsStringAsync();
        Assert.DoesNotContain(ci, successBody + conflictBody);
        Assert.DoesNotContain(phone, successBody + conflictBody);
        Assert.NotEmpty(logs.Messages);
        Assert.DoesNotContain(logs.Messages, line => line.Contains(ci) || line.Contains(phone));
    }

    private sealed class CapturedLogs : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel level,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Messages.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose() { }
    }

    [Fact]
    public async Task AssistedEnrollmentRequiresSecretaryAndPersistsJwtOperator()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var leader = await CreatePersonAsync("9100021", "Dirigente");
        leader.FormationCondition = "LEADER";
        var secretary = await CreatePersonAsync("9100022", "Secretaria");
        db.ScoutLeaders.Add(new ScoutLeader { PersonId = leader.Id });
        await db.SaveChangesAsync();
        var url = $"/api/v1/secretariat/participants/{leader.Id}/sessions/{session.Id}/enrollments";
        using var anonymous = await client.PostAsync(url, null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var forbiddenRequest = new HttpRequestMessage(HttpMethod.Post, url);
        forbiddenRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(leader)
        );
        using var forbidden = await client.SendAsync(forbiddenRequest);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(
                new { ci = leader.IdCard, registeredByUserId = userIds[leader.Id] }
            ),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var enrollment = await db
            .TrainingModuleEnrollments.Include(e => e.EnrollmentSource)
            .SingleAsync(e => e.TrainingModuleSessionId == session.Id);
        Assert.Equal(userIds[secretary.Id], enrollment.RegisteredByUserId);
        Assert.Equal("SECRETARIAT", enrollment.EnrollmentSource.Code);
        Assert.Equal("LEADER", enrollment.FormationCondition);
    }

    [Fact]
    public async Task SecretariatAndSelfServiceCompeteForLastSeat()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var first = await CreatePersonAsync("9100011", "Ana");
        var second = await CreatePersonAsync("9100012", "Beto");
        second.FormationCondition = "LEADER";
        var secretary = await CreatePersonAsync("9100013", "Secretaria");
        db.ScoutLeaders.Add(new ScoutLeader { PersonId = second.Id });
        await db.SaveChangesAsync();
        using var assisted = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/secretariat/participants/{second.Id}/sessions/{session.Id}/enrollments"
        )
        {
            Content = JsonContent.Create(new { ci = second.IdCard }),
        };
        assisted.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );
        var responses = await Task.WhenAll(
            client.SendAsync(EnrollRequest(session.Id, first)),
            client.SendAsync(assisted)
        );
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(
            1,
            await db.TrainingModuleEnrollments.CountAsync(e =>
                e.TrainingModuleSessionId == session.Id
            )
        );
        foreach (var response in responses)
            response.Dispose();
    }

    [Fact]
    public async Task TwoSelfServiceRequestsForTheLastSeatLeaveOneEnrollment()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var first = await CreatePersonAsync("9100001", "Ana");
        var second = await CreatePersonAsync("9100002", "Beto");

        var responses = await Task.WhenAll(
            client.SendAsync(EnrollRequest(session.Id, first)),
            client.SendAsync(EnrollRequest(session.Id, second))
        );

        try
        {
            Assert.Equal(
                1,
                responses.Count(response => response.StatusCode == HttpStatusCode.Created)
            );
            Assert.Equal(
                1,
                responses.Count(response => response.StatusCode == HttpStatusCode.Conflict)
            );
            Assert.Equal(
                1,
                await db.TrainingModuleEnrollments.CountAsync(enrollment =>
                    enrollment.TrainingModuleSessionId == session.Id
                )
            );
            Assert.Null(
                (
                    await db.TrainingModuleEnrollments.SingleAsync(e =>
                        e.TrainingModuleSessionId == session.Id
                    )
                ).FormationCondition
            );
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    [Fact]
    public async Task DuplicateDoesNotConsumeASeat()
    {
        var session = await CreateSessionAsync(capacity: 2);
        var first = await CreatePersonAsync("9200001", "Carla");
        var second = await CreatePersonAsync("9200002", "Diego");

        var duplicates = await Task.WhenAll(
            client.SendAsync(EnrollRequest(session.Id, first)),
            client.SendAsync(EnrollRequest(session.Id, first))
        );
        try
        {
            Assert.Equal(
                1,
                duplicates.Count(response => response.StatusCode == HttpStatusCode.Created)
            );
            Assert.Equal(
                1,
                duplicates.Count(response => response.StatusCode == HttpStatusCode.Conflict)
            );
        }
        finally
        {
            foreach (var response in duplicates)
                response.Dispose();
        }

        using var secondResponse = await client.SendAsync(EnrollRequest(session.Id, second));
        Assert.Equal(HttpStatusCode.Created, secondResponse.StatusCode);
        Assert.Equal(
            2,
            await db.TrainingModuleEnrollments.CountAsync(enrollment =>
                enrollment.TrainingModuleSessionId == session.Id
            )
        );
    }

    [Fact]
    public async Task ClosedRegistrationDoesNotConsumeASeat()
    {
        var session = await CreateSessionAsync(capacity: 1, isRegistrationOpen: false);
        var person = await CreatePersonAsync("9300001", "Elena");

        using var response = await client.SendAsync(EnrollRequest(session.Id, person));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(
            await db
                .TrainingModuleEnrollments.Where(enrollment =>
                    enrollment.TrainingModuleSessionId == session.Id
                )
                .ToListAsync()
        );
    }

    [Fact]
    public async Task CancelledSessionDoesNotConsumeASeat()
    {
        var session = await CreateSessionAsync(capacity: 1, status: cancelled);
        var person = await CreatePersonAsync("9400001", "Fabián");

        using var response = await client.SendAsync(EnrollRequest(session.Id, person));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(
            await db
                .TrainingModuleEnrollments.Where(enrollment =>
                    enrollment.TrainingModuleSessionId == session.Id
                )
                .ToListAsync()
        );
    }

    [Fact]
    public async Task SessionCapacityWinsOverTheFacilityCapacity()
    {
        var facility = new Facility { Name = "Sede ficticia", Capacity = 10 };
        db.Facilities.Add(facility);
        await db.SaveChangesAsync();
        var session = await CreateSessionAsync(capacity: 1, facilityId: facility.Id);
        var first = await CreatePersonAsync("9500001", "Gabriela");
        var second = await CreatePersonAsync("9500002", "Hugo");

        using var firstResponse = await client.SendAsync(EnrollRequest(session.Id, first));
        using var secondResponse = await client.SendAsync(EnrollRequest(session.Id, second));

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
        Assert.Equal(
            1,
            await db.TrainingModuleEnrollments.CountAsync(enrollment =>
                enrollment.TrainingModuleSessionId == session.Id
            )
        );
    }

    [Fact]
    public async Task TheInternalSpeakerCannotEnrollInTheirOwnProgramming()
    {
        var session = await CreateSessionAsync(capacity: 5);
        var speaker = await CreatePersonAsync("9100201", "Disertante");
        await AssignSpeakerAsync(session.Id, speaker);
        var other = await CreatePersonAsync("9100204", "Otra");
        Assert.True((await CalendarEntryAsync(session.Id, speaker)).IsInstructor);
        Assert.False((await CalendarEntryAsync(session.Id, other)).IsInstructor);
        Assert.False((await CalendarEntryAsync(session.Id, null)).IsInstructor);

        using var response = await client.SendAsync(EnrollRequest(session.Id, speaker));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(await EnrolledPersonsAsync(session.Id));
    }

    [Fact]
    public async Task SecretariatCannotEnrollTheInternalSpeakerEither()
    {
        var session = await CreateSessionAsync(capacity: 5);
        var speaker = await CreatePersonAsync("9100202", "Disertante");
        speaker.FormationCondition = "LEADER";
        db.ScoutLeaders.Add(new ScoutLeader { PersonId = speaker.Id });
        await AssignSpeakerAsync(session.Id, speaker);
        var secretary = await CreatePersonAsync("9100203", "Secretaria");
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/secretariat/participants/{speaker.Id}/sessions/{session.Id}/enrollments"
        )
        {
            Content = JsonContent.Create(new { ci = speaker.IdCard }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ProblemDetails>())!;
        Assert.Equal("urn:dsc:enrollment:instructor", problem.Type);
        Assert.Empty(await EnrolledPersonsAsync(session.Id));
    }

    private async Task AssignSpeakerAsync(long sessionId, Person speaker)
    {
        var schedule = await db.TrainingModuleSchedules.FirstAsync(x =>
            x.TrainingModuleSessionId == sessionId
        );
        await db
            .TrainingModuleInstructors.Where(x => x.TrainingModuleScheduleId == schedule.Id)
            .ExecuteDeleteAsync();
        db.TrainingModuleInstructors.Add(
            new TrainingModuleInstructor
            {
                TrainingModuleScheduleId = schedule.Id,
                InstructorType = InstructorType.Internal,
                PersonId = speaker.Id,
                UserId = userIds[speaker.Id],
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task CancellingFreesTheSeatRemovesOnlyTheCallerAndAllowsReenrolling()
    {
        var session = await CreateSessionAsync(capacity: 2);
        var caller = await CreatePersonAsync("9600001", "Inés");
        var other = await CreatePersonAsync("9600002", "Julio");
        foreach (var person in new[] { caller, other })
        {
            using var enrolled = await client.SendAsync(EnrollRequest(session.Id, person));
            Assert.Equal(HttpStatusCode.Created, enrolled.StatusCode);
        }
        await db
            .TrainingModuleSessions.Where(item => item.Id == session.Id)
            .ExecuteUpdateAsync(update =>
                update.SetProperty(item => item.IsRegistrationOpen, false)
            );

        using var response = await client.SendAsync(CancelRequest(session.Id, caller));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<CalendarSessionDto>())!;
        Assert.False(updated.IsEnrolled);
        Assert.False(updated.CanCancelEnrollment);
        Assert.Equal(1, updated.EnrolledCount);
        Assert.Equal(1, updated.RemainingSeats);
        Assert.Equal([other.Id], await EnrolledPersonsAsync(session.Id));

        await db
            .TrainingModuleSessions.Where(item => item.Id == session.Id)
            .ExecuteUpdateAsync(update =>
                update.SetProperty(item => item.IsRegistrationOpen, true)
            );
        using var again = await client.SendAsync(EnrollRequest(session.Id, caller));
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    [Fact]
    public async Task CancellingRequiresASessionAPersonAndAnExistingEnrollment()
    {
        var session = await CreateSessionAsync(capacity: 2);
        var enrolled = await CreatePersonAsync("9610001", "Karen");
        var stranger = await CreatePersonAsync("9610002", "Luis");
        using var enrollment = await client.SendAsync(EnrollRequest(session.Id, enrolled));

        using var anonymous = await client.DeleteAsync($"{Calendar}/{session.Id}/enrollments/me");
        using var withoutPersonRequest = CancelRequest(session.Id, enrolled);
        withoutPersonRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(enrolled, includePerson: false)
        );
        using var withoutPerson = await client.SendAsync(withoutPersonRequest);
        using var notEnrolled = await client.SendAsync(CancelRequest(session.Id, stranger));
        using var unknown = await client.SendAsync(CancelRequest(987654, enrolled));

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, withoutPerson.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, notEnrolled.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal([enrolled.Id], await EnrolledPersonsAsync(session.Id));
    }

    [Theory]
    [InlineData("started")]
    [InlineData("cancelled")]
    [InlineData("attendance")]
    public async Task AnEnrollmentThatCanNoLongerBeCancelledIsKept(string reason)
    {
        var session = await CreateSessionAsync(capacity: 1);
        var person = await CreatePersonAsync("9620001", "Marta");
        using var enrolled = await client.SendAsync(EnrollRequest(session.Id, person));
        switch (reason)
        {
            case "started":
                db.TrainingModuleSchedules.Add(
                    new TrainingModuleSchedule
                    {
                        TrainingModuleSessionId = session.Id,
                        PartNumber = 2,
                        SessionDate = new DateOnly(2020, 1, 1),
                        StartTime = new TimeOnly(8, 30),
                        EndTime = new TimeOnly(12, 30),
                    }
                );
                break;
            case "cancelled":
                session.TrainingModuleSessionStatusId = cancelled.Id;
                break;
            default:
                AddAttendance(db, session, person);
                break;
        }
        db.TrainingModuleSessions.Update(session);
        await db.SaveChangesAsync();

        using var response = await client.SendAsync(CancelRequest(session.Id, person));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual("", problem.GetProperty("detail").GetString());
        Assert.Equal([person.Id], await EnrolledPersonsAsync(session.Id));
        Assert.False((await CalendarEntryAsync(session.Id, person)).CanCancelEnrollment);
    }

    [Fact]
    public async Task CalendarOffersCancellingOnlyToTheEnrolledPerson()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var enrolled = await CreatePersonAsync("9630001", "Nora");
        var other = await CreatePersonAsync("9630002", "Óscar");
        using var response = await client.SendAsync(EnrollRequest(session.Id, enrolled));

        Assert.True((await CalendarEntryAsync(session.Id, enrolled)).CanCancelEnrollment);
        Assert.False((await CalendarEntryAsync(session.Id, other)).CanCancelEnrollment);
        Assert.False((await CalendarEntryAsync(session.Id, null)).CanCancelEnrollment);
    }

    [Fact]
    public async Task CancellingWaitsForAttendanceBeingRecordedAndThenIsRejected()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var person = await CreatePersonAsync("9640001", "Pablo");
        using var enrolled = await client.SendAsync(EnrollRequest(session.Id, person));
        await using var recording = postgres.Open(db.Database.GetConnectionString()!);
        await using var transaction = await recording.Database.BeginTransactionAsync();
        await new TrainingModuleSessionRepository(recording).LockProgrammingAsync(session.Id);

        var pending = client.SendAsync(CancelRequest(session.Id, person));
        await db.AssertBlockedByAsync(recording);
        AddAttendance(recording, session, person);
        await recording.SaveChangesAsync();
        await transaction.CommitAsync();

        using var response = await pending;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal([person.Id], await EnrolledPersonsAsync(session.Id));
    }

    [Fact]
    public async Task SimultaneousCancellationsRemoveTheEnrollmentOnce()
    {
        var session = await CreateSessionAsync(capacity: 1);
        var person = await CreatePersonAsync("9650001", "Raúl");
        using var enrolled = await client.SendAsync(EnrollRequest(session.Id, person));

        var responses = await Task.WhenAll(
            client.SendAsync(CancelRequest(session.Id, person)),
            client.SendAsync(CancelRequest(session.Id, person))
        );

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.NotFound],
            responses.Select(response => response.StatusCode).Order()
        );
        foreach (var response in responses)
            response.Dispose();
    }

    [Theory]
    [InlineData(AccountInvitation.Sent, AccountInvitation.Sent)]
    [InlineData(AccountInvitation.Pending, AccountInvitation.Closed)]
    public async Task SomeoneEnrolledBySecretariatCanCancelAndTheInvitationSurvives(
        string status,
        string expected
    )
    {
        var session = await CreateSessionAsync(capacity: 2);
        var secretary = await CreatePersonAsync("9660001", "Secretaria");
        using var created = await client.SendAsync(
            NewLeaderRequest(session.Id, secretary, "9660002")
        );
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var user = await db
            .Users.Include(u => u.Person)
            .SingleAsync(u => u.Email == "ana@example.test");
        user.UserStatusId = userStatus.Id;
        userIds[user.PersonId] = user.Id;
        var invitation = await db.AccountInvitations.SingleAsync();
        var enrollmentId = invitation.EnrollmentId;
        invitation.Status = status;
        await db.SaveChangesAsync();

        using var response = await client.SendAsync(CancelRequest(session.Id, user.Person));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await EnrolledPersonsAsync(session.Id));
        var kept = await db.AccountInvitations.AsNoTracking().SingleAsync();
        Assert.Equal(invitation.Id, kept.Id);
        Assert.Null(kept.EnrollmentId);
        Assert.Equal(expected, kept.Status);

        using var list = await client.SendAsync(
            SecretaryRequest(HttpMethod.Get, "pending", secretary)
        );
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(0, (await list.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
        using var retry = await client.SendAsync(
            SecretaryRequest(HttpMethod.Post, $"{enrollmentId}/retry", secretary)
        );
        Assert.Equal(HttpStatusCode.NotFound, retry.StatusCode);

        using var again = await client.SendAsync(EnrollRequest(session.Id, user.Person));
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    private void AddAttendance(
        ScoutDbContext context,
        TrainingModuleSession session,
        Person person
    ) =>
        context.AttendanceLists.Add(
            new AttendanceList
            {
                TrainingModuleScheduleId = session.Schedules.First().Id,
                TrainingModuleSessionId = session.Id,
                RecordedByUserId = userIds[person.Id],
                RecordedAt = DateTime.UtcNow,
            }
        );

    private async Task<CalendarSessionDto> CalendarEntryAsync(long sessionId, Person? person)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Calendar);
        if (person is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(person));
        using var response = await client.SendAsync(request);
        return (await response.Content.ReadFromJsonAsync<CalendarSessionDto[]>())!.Single(item =>
            item.Id == sessionId
        );
    }

    private Task<long[]> EnrolledPersonsAsync(long sessionId) =>
        db
            .TrainingModuleEnrollments.Where(item => item.TrainingModuleSessionId == sessionId)
            .Select(item => item.PersonId)
            .ToArrayAsync();

    private HttpRequestMessage SecretaryRequest(HttpMethod method, string path, Person secretary)
    {
        var request = new HttpRequestMessage(method, $"/api/v1/secretariat/invitations/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Token(secretary, "DISTRICT_SECRETARY")
        );
        return request;
    }

    private HttpRequestMessage CancelRequest(long sessionId, Person person)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"{Calendar}/{sessionId}/enrollments/me"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(person));
        return request;
    }

    private async Task<TrainingModuleSession> CreateSessionAsync(
        int capacity,
        bool isRegistrationOpen = true,
        TrainingModuleSessionStatus? status = null,
        long? facilityId = null
    )
    {
        var session = new TrainingModuleSession
        {
            TrainingModuleId = module.Id,
            TrainingModuleSessionStatusId = (status ?? open).Id,
            IsRegistrationOpen = isRegistrationOpen,
            Capacity = capacity,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2099, 12, 5),
                    StartTime = new TimeOnly(8, 30),
                    EndTime = new TimeOnly(12, 30),
                    FacilityId = facilityId,
                },
            ],
        };
        db.TrainingModuleSessions.Add(session);
        await db.SaveChangesAsync();
        return session;
    }

    private async Task<Person> CreatePersonAsync(string idCard, string firstName)
    {
        var person = new Person
        {
            IdCard = idCard,
            FirstName = firstName,
            FirstLastName = "Prueba",
            PersonStatusId = personStatus.Id,
        };
        db.Persons.Add(person);
        await db.SaveChangesAsync();
        var user = new User
        {
            PersonId = person.Id,
            UserStatusId = userStatus.Id,
            Username = idCard,
            Email = $"{idCard}@example.test",
            Password = "ficticia",
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        userIds[person.Id] = user.Id;
        return person;
    }

    private HttpRequestMessage EnrollRequest(long sessionId, Person person)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{Calendar}/{sessionId}/enrollments"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(person));
        return request;
    }

    private string Token(Person person, string role = "SCOUT_LEADER", bool includePerson = true)
    {
        var token = new JwtSecurityToken(
            claims:
            [
                new Claim("sub", userIds[person.Id].ToString()),
                .. includePerson
                    ? [new Claim("personId", person.Id.ToString())]
                    : Array.Empty<Claim>(),
                new Claim("roles", role),
            ],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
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
