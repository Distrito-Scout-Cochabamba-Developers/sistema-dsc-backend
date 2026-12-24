using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DSC.UnitTests.Application;

public class CalendarSessionHandlerTests
{
    private static ScoutDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ScoutDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        var db = new ScoutDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }

    private static async Task<TrainingModule> SeedModuleAsync(ScoutDbContext db)
    {
        db.Persons.AddRange(
            Enumerable
                .Range(1, 4)
                .Select(id => new Person
                {
                    Id = id,
                    IdCard = id.ToString(),
                    FirstName = "Prueba",
                    FirstLastName = "Persona",
                    PersonStatusId = 1,
                })
        );
        db.TrainingLines.Add(new TrainingLine(1, "PJ", "Programa de Jóvenes"));
        db.TrainingModuleSessionStatuses.AddRange(
            new TrainingModuleSessionStatus
            {
                Id = 1,
                Code = "OPEN",
                Name = "Abierta",
            },
            new TrainingModuleSessionStatus
            {
                Id = 2,
                Code = "CANCELLED",
                Name = "Cancelada",
            },
            new TrainingModuleSessionStatus
            {
                Id = 3,
                Code = "CLOSED",
                Name = "Cerrada",
            }
        );
        db.EnrollmentSources.Add(
            new EnrollmentSource
            {
                Id = 1,
                Code = "AUTHENTICATED_USER",
                Name = "Usuario autenticado",
            }
        );
        var module = new TrainingModule
        {
            Name = "Primeros auxilios",
            ModuleLines = [new TrainingModuleLine { TrainingLineId = 1 }],
        };
        db.TrainingModules.Add(module);
        await db.SaveChangesAsync();
        return module;
    }

    [Fact]
    public async Task Create_ShouldPersistScheduleAndExposeCalendarDto()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var clock = new FixedTimeProvider(
            new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero)
        );
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        var result = await handler.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 11, 28),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );

        Assert.True(result.Id > 0);
        Assert.Equal(module.Id.ToString(), result.ModuleCode);
        Assert.Equal("Primeros auxilios", result.ModuleName);
        Assert.Equal("PJ", result.ModuleTypeCode);
        Assert.Equal("SCHEDULED", result.Status);
        Assert.Equal(new TimeSpan(-4, 0, 0), result.StartsAt.Offset);
        Assert.Equal(8, result.StartsAt.Hour);
        Assert.Equal(30, result.StartsAt.Minute);
        Assert.Null(result.Capacity);
        Assert.Equal(0, result.EnrolledCount);
        Assert.False(result.IsEnrolled);
    }

    [Fact]
    public async Task Create_WhenPlannedStatusMissing_ShouldInsertCatalogRow()
    {
        using var db = CreateDb();
        db.TrainingLines.Add(new TrainingLine(1, "PJ", "Programa de Jóvenes"));
        var module = new TrainingModule
        {
            Name = "Primeros auxilios",
            ModuleLines = [new TrainingModuleLine { TrainingLineId = 1 }],
        };
        db.TrainingModules.Add(module);
        await db.SaveChangesAsync();

        var clock = new FixedTimeProvider(
            new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero)
        );
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        var result = await handler.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 1),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );

        Assert.Equal("SCHEDULED", result.Status);
        Assert.Equal("PLANNED", db.TrainingModuleSessionStatuses.Single().Code);
    }

    [Fact]
    public async Task Create_WithoutSchedules_ShouldValidate()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db)
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    module.Id,
                    new WriteTrainingModuleSessionDto([], Instructor: TestInstructor.Common)
                )
            )
        );
    }

    [Fact]
    public async Task List_ShouldFilterByScheduleDate()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
        var create = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );
        await create.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 11, 10),
                            new TimeOnly(9, 0),
                            new TimeOnly(11, 0),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );
        await create.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 1),
                            new TimeOnly(9, 0),
                            new TimeOnly(11, 0),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );

        var list = new ListCalendarSessionsQueryHandler(
            new TrainingModuleSessionRepository(db),
            new FakeCurrentUser(),
            TimeProvider.System
        );

        var december = await list.HandleAsync(
            new ListCalendarSessionsQuery(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31))
        );

        Assert.Equal(
            new DateOnly(2026, 12, 1),
            DateOnly.FromDateTime(december.Single().StartsAt.DateTime)
        );
    }

    [Fact]
    public async Task Enroll_ShouldMarkPersonAndCount()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
        var created = await new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        ).HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 11, 28),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );

        var user = new FakeCurrentUser { Id = 9, PersonId = 4 };
        var enroll = CreateEnrollHandler(db, user);

        var result = await enroll.HandleAsync(new EnrollInCalendarSessionCommand(created.Id));

        Assert.Equal("SCHEDULED", result.Session.Status);
        Assert.True(result.EnrollmentId > 0);
        Assert.True(result.Session.IsEnrolled);
        Assert.Equal(1, result.Session.EnrolledCount);
    }

    [Fact]
    public async Task Enroll_Duplicate_ShouldConflict()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
        var created = await new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        ).HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 11, 28),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );

        var enroll = CreateEnrollHandler(db, new FakeCurrentUser { Id = 9, PersonId = 4 });
        await enroll.HandleAsync(new EnrollInCalendarSessionCommand(created.Id));

        var error = await Assert.ThrowsAsync<AlreadyEnrolledException>(() =>
            enroll.HandleAsync(new EnrollInCalendarSessionCommand(created.Id))
        );
        Assert.Contains("inscrito", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Enroll_Cancelled_ShouldConflict()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
        var created = await new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        ).HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 11, 28),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    StatusCode: "CANCELLED",
                    Instructor: TestInstructor.Common
                )
            )
        );

        var enroll = CreateEnrollHandler(db, new FakeCurrentUser { Id = 9, PersonId = 4 });

        var error = await Assert.ThrowsAsync<SessionCancelledException>(() =>
            enroll.HandleAsync(new EnrollInCalendarSessionCommand(created.Id))
        );
        Assert.Contains("cancelada", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Enroll_FullFacility_ShouldConflict()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        db.FacilityTypes.Add(
            new FacilityType
            {
                Id = 1,
                Code = "HALL",
                Name = "Salón",
            }
        );
        db.Facilities.Add(
            new Facility
            {
                Id = 10,
                FacilityTypeId = 1,
                Name = "Sala 1",
                Capacity = 1,
                IsActive = true,
            }
        );
        await db.SaveChangesAsync();

        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
        var created = await new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        ).HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 11, 28),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            FacilityId: 10,
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );

        var first = CreateEnrollHandler(db, new FakeCurrentUser { Id = 1, PersonId = 1 });
        await first.HandleAsync(new EnrollInCalendarSessionCommand(created.Id));

        var second = CreateEnrollHandler(db, new FakeCurrentUser { Id = 2, PersonId = 2 });
        var error = await Assert.ThrowsAsync<SessionFullException>(() =>
            second.HandleAsync(new EnrollInCalendarSessionCommand(created.Id))
        );
        Assert.Contains("cupo", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static EnrollInCalendarSessionCommandHandler CreateEnrollHandler(
        ScoutDbContext db,
        ICurrentUser user
    )
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
        var repository = new TrainingModuleSessionRepository(db, clock);
        return new EnrollInCalendarSessionCommandHandler(
            new EnrollParticipantInSessionCommandHandler(repository, new UnitOfWork(db)),
            repository,
            user,
            clock
        );
    }

    [Fact]
    public async Task Create_WithoutStatusCode_ShouldDefaultToPlannedAndRecordStatusHistory()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var nowUtc = new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero); // 10:00 -04:00
        var clock = new FixedTimeProvider(nowUtc);
        var currentUser = new FakeCurrentUser { Id = 42, PersonId = 4 };
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock,
            currentUser
        );

        var result = await handler.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 5),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );

        Assert.Equal("SCHEDULED", result.Status);
        var persisted = await db
            .TrainingModuleSessions.Include(s => s.Status)
            .Include(s => s.StatusHistories)
            .SingleAsync(s => s.Id == result.Id);
        Assert.Equal("PLANNED", persisted.Status.Code);
        var history = Assert.Single(persisted.StatusHistories);
        Assert.Equal(persisted.TrainingModuleSessionStatusId, history.StatusId);
        Assert.Equal(42L, history.ChangedByUserId);
        Assert.Equal(nowUtc.UtcDateTime, history.ChangedAt);
    }

    [Fact]
    public async Task Create_WhenStartIsInPastInBolivia_ShouldThrowRequestValidationException()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        // 2026-12-01T01:00:00Z == 2026-11-30 21:00:00 -04:00 (Cochabamba)
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    module.Id,
                    new WriteTrainingModuleSessionDto(
                        [
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 11, 30),
                                new TimeOnly(20, 30),
                                new TimeOnly(22, 0),
                                Modality: "IN_PERSON"
                            ),
                        ],
                        Instructor: TestInstructor.Common
                    )
                )
            )
        );
    }

    [Fact]
    public async Task Create_WhenUserUnauthenticated_ShouldRecordStatusHistoryWithNullUser()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var nowUtc = new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero);
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            new FixedTimeProvider(nowUtc),
            new FakeCurrentUser { Id = null, PersonId = null }
        );

        var result = await handler.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 5),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );

        var history = await db.TrainingModuleSessionStatusHistories.SingleAsync(h =>
            h.TrainingModuleSessionId == result.Id
        );
        Assert.Null(history.ChangedByUserId);
    }

    [Fact]
    public async Task ListFacilities_ShouldReturnOnlyActiveFacilitiesOrderedByName()
    {
        using var db = CreateDb();
        var hallType = new FacilityType
        {
            Id = 1,
            Code = "HALL",
            Name = "Salón",
        };
        db.FacilityTypes.Add(hallType);
        db.Facilities.AddRange(
            new Facility
            {
                Id = 1,
                FacilityTypeId = 1,
                Code = "ZONA-B",
                Name = "Salón Z",
                PhysicalAddress = "Calle 2",
                Capacity = 40,
                IsActive = true,
            },
            new Facility
            {
                Id = 2,
                FacilityTypeId = 1,
                Code = "INACTIVA",
                Name = "Sede Cerrada",
                Capacity = 10,
                IsActive = false,
            },
            new Facility
            {
                Id = 3,
                FacilityTypeId = 1,
                Code = "CASA-A",
                Name = "Casa Distrital",
                PhysicalAddress = "Av. Heroínas 100",
                Capacity = null,
                IsActive = true,
            }
        );
        await db.SaveChangesAsync();

        var handler = new ListFacilitiesQueryHandler(new TrainingModuleSessionRepository(db));

        var result = await handler.HandleAsync();

        Assert.Equal(2, result.Count);
        Assert.Equal(["Casa Distrital", "Salón Z"], result.Select(item => item.Name).ToArray());
        Assert.Equal("Av. Heroínas 100", result[0].PhysicalAddress);
        Assert.Null(result[0].Capacity);
        Assert.Equal("HALL", result[0].FacilityTypeCode);
        Assert.Equal("Salón", result[0].FacilityTypeName);
        Assert.Equal((short)40, result[1].Capacity);
    }

    [Fact]
    public async Task Create_WithCustomLocation_ShouldPersistAndExposeLocation()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        db.FacilityTypes.Add(
            new FacilityType
            {
                Id = 1,
                Code = "HALL",
                Name = "Salón",
            }
        );
        db.Facilities.Add(
            new Facility
            {
                Id = 10,
                FacilityTypeId = 1,
                Name = "Casa Distrital",
                IsActive = true,
            }
        );
        await db.SaveChangesAsync();

        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        var virtualOnly = await handler.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 5),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            CustomLocation: "  https://meet.google.com/scout-cbba  ",
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );
        Assert.Equal("https://meet.google.com/scout-cbba", virtualOnly.Location);

        var hybrid = await handler.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 6),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            FacilityId: 10,
                            CustomLocation: "Salón B",
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );
        Assert.Equal("Casa Distrital · Salón B", hybrid.Location);
    }

    [Fact]
    public async Task Create_WithCustomLocationExceeding200Chars_ShouldThrowRequestValidationException()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    module.Id,
                    new WriteTrainingModuleSessionDto(
                        [
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 12, 5),
                                new TimeOnly(8, 30),
                                new TimeOnly(12, 30),
                                CustomLocation: new string('a', 201),
                                Modality: "IN_PERSON"
                            ),
                        ],
                        Instructor: TestInstructor.Common
                    )
                )
            )
        );
    }

    [Fact]
    public async Task Create_WithExplicitNullCapacityAndNoFacility_ShouldAllowWithoutCanExpandCapacity()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        var result = await handler.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                module.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 5),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            CustomLocation: "Virtual Zoom",
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
                {
                    Capacity = null,
                },
                CanExpandCapacity: false
            )
        );

        Assert.Null(result.Capacity);
        Assert.Null(result.RemainingSeats);
        Assert.Equal("Virtual Zoom", result.Location);
    }

    [Fact]
    public async Task Create_WithNegativeCapacity_ShouldThrowRequestValidationException()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    module.Id,
                    new WriteTrainingModuleSessionDto(
                        [
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 12, 5),
                                new TimeOnly(8, 30),
                                new TimeOnly(12, 30),
                                Modality: "IN_PERSON"
                            ),
                        ],
                        Instructor: TestInstructor.Common
                    )
                    {
                        Capacity = -1,
                    },
                    CanExpandCapacity: true
                )
            )
        );
    }

    [Fact]
    public async Task Create_WhenSecondBlockIsInPast_ShouldThrowRequestValidationException()
    {
        using var db = CreateDb();
        var module = await SeedModuleAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    module.Id,
                    new WriteTrainingModuleSessionDto(
                        [
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 12, 5),
                                new TimeOnly(8, 30),
                                new TimeOnly(12, 30),
                                PartNumber: 1,
                                Modality: "IN_PERSON"
                            ),
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 11, 29),
                                new TimeOnly(14, 0),
                                new TimeOnly(16, 0),
                                PartNumber: 2,
                                Modality: "IN_PERSON"
                            ),
                        ],
                        Instructor: TestInstructor.Common
                    )
                )
            )
        );
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FakeCurrentUser : ICurrentUser
    {
        public long? Id { get; init; }
        public long? PersonId { get; init; }
        public string? Username => "tester";
        public string? Email => "tester@example.test";
        public IEnumerable<string> Roles => [];
        public bool IsAuthenticated => PersonId is not null;

        public bool IsInRole(string role) => false;
    }
}
