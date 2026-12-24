using DSC.Application.Commands;
using DSC.Application.DTOs;
using DSC.Application.Queries;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DSC.UnitTests.Application;

public class AdminSessionManagementHandlerTests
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

    private static async Task<SeedContext> SeedAsync(ScoutDbContext db)
    {
        var activePersonStatus = new PersonStatus
        {
            Id = 1,
            Code = "ACTIVE",
            Name = "Activo",
        };
        var activeUserStatus = new UserStatus
        {
            Id = 1,
            Code = "ACTIVE",
            Name = "Activo",
        };
        db.PersonStatuses.Add(activePersonStatus);
        db.UserStatuses.Add(activeUserStatus);

        var instructorPerson = new Person
        {
            Id = 10,
            IdCard = "90010",
            FirstName = "Daniel",
            FirstLastName = "Vargas",
            PersonStatusId = 1,
            FormationCondition = "LEADER",
        };
        var enrolledPerson1 = new Person
        {
            Id = 11,
            IdCard = "90011",
            FirstName = "Ana",
            FirstLastName = "Quispe",
            PersonStatusId = 1,
            FormationCondition = "LEADER",
        };
        var enrolledPerson2 = new Person
        {
            Id = 12,
            IdCard = "90012",
            FirstName = "Luis",
            FirstLastName = "Mamani",
            PersonStatusId = 1,
            FormationCondition = "ROVER",
        };
        db.Persons.AddRange(instructorPerson, enrolledPerson1, enrolledPerson2);

        var instructorUser = new User
        {
            Id = 10,
            PersonId = 10,
            Username = "daniel.vargas",
            Email = "daniel@example.test",
            Password = "hash",
            UserStatusId = 1,
        };
        db.Users.Add(instructorUser);

        var line = new TrainingLine(1, "AE", "Adultos en el Escultismo");
        db.TrainingLines.Add(line);

        var planned = new TrainingModuleSessionStatus
        {
            Id = 1,
            Code = "PLANNED",
            Name = "Planificada",
        };
        var open = new TrainingModuleSessionStatus
        {
            Id = 2,
            Code = "OPEN",
            Name = "Inscripción abierta",
        };
        var closed = new TrainingModuleSessionStatus
        {
            Id = 3,
            Code = "CLOSED",
            Name = "Cerrada",
        };
        var cancelled = new TrainingModuleSessionStatus
        {
            Id = 4,
            Code = "CANCELLED",
            Name = "Cancelada",
        };
        db.TrainingModuleSessionStatuses.AddRange(planned, open, closed, cancelled);

        var facilityType = new FacilityType
        {
            Id = 1,
            Code = "HALL",
            Name = "Salón",
        };
        db.FacilityTypes.Add(facilityType);
        var facilityA = new Facility
        {
            Id = 1,
            FacilityTypeId = 1,
            Code = "CASA",
            Name = "Casa Distrital",
            Capacity = 25,
            IsActive = true,
        };
        var facilityB = new Facility
        {
            Id = 2,
            FacilityTypeId = 1,
            Code = "CAMPO",
            Name = "Campo Escuela",
            Capacity = 40,
            IsActive = true,
        };
        db.Facilities.AddRange(facilityA, facilityB);

        var source = new EnrollmentSource
        {
            Id = 1,
            Code = "AUTHENTICATED_USER",
            Name = "Usuario autenticado",
        };
        db.EnrollmentSources.Add(source);

        var module = new TrainingModule
        {
            Id = 1,
            Name = "Liderazgo Distrital",
            ModuleLines = [new TrainingModuleLine { TrainingLineId = 1 }],
        };
        db.TrainingModules.Add(module);
        await db.SaveChangesAsync();

        return new SeedContext(
            module,
            instructorUser,
            enrolledPerson1,
            enrolledPerson2,
            facilityA,
            facilityB
        );
    }

    [Fact]
    public async Task ListAdminSessions_ShouldReturnDetailedSchedulesInstructorsAndEditabilityFlags()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);

        // 2026-12-01 10:00:00 -04:00 (14:00:00Z)
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));

        var futureSession = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 1, // PLANNED
            IsRegistrationOpen = true,
            Capacity = 20,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    PartTitle = "Mañana",
                    SessionDate = new DateOnly(2026, 12, 5),
                    StartTime = new TimeOnly(8, 30),
                    EndTime = new TimeOnly(12, 30),
                    FacilityId = seed.FacilityA.Id,
                    CustomLocation = "Salón 1",
                },
            ],
            Enrollments =
            [
                new TrainingModuleEnrollment
                {
                    PersonId = seed.Enrolled1.Id,
                    EnrollmentSourceId = 1,
                },
            ],
        };
        db.TrainingModuleSessions.Add(futureSession);
        await db.SaveChangesAsync();

        var futureSchedule = futureSession.Schedules.Single();
        db.TrainingModuleInstructors.Add(
            new TrainingModuleInstructor
            {
                TrainingModuleScheduleId = futureSchedule.Id,
                InstructorType = InstructorType.Internal,
                PersonId = seed.InstructorUser.PersonId,
                UserId = seed.InstructorUser.Id,
            }
        );

        var finishedByTime = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 2, // OPEN but ended at 09:00 -04:00
            IsRegistrationOpen = true,
            Capacity = 15,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 1),
                    StartTime = new TimeOnly(7, 0),
                    EndTime = new TimeOnly(9, 0),
                    CustomLocation = "Virtual",
                },
            ],
        };
        var closedSession = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 3, // CLOSED
            IsRegistrationOpen = false,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 10),
                    StartTime = new TimeOnly(8, 0),
                    EndTime = new TimeOnly(12, 0),
                },
            ],
        };
        var cancelledSession = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 4, // CANCELLED
            IsRegistrationOpen = false,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 12),
                    StartTime = new TimeOnly(8, 0),
                    EndTime = new TimeOnly(12, 0),
                },
            ],
        };
        db.TrainingModuleSessions.AddRange(finishedByTime, closedSession, cancelledSession);
        await db.SaveChangesAsync();

        var handler = new ListAdminModuleSessionsQueryHandler(
            new TrainingModuleSessionRepository(db),
            new TrainingModuleRepository(db),
            clock
        );

        var result = await handler.HandleAsync(new ListAdminModuleSessionsQuery(seed.Module.Id));

        Assert.Equal(4, result.Count);

        var futureDto = Assert.Single(result, item => item.Id == futureSession.Id);
        Assert.Equal(seed.Module.Id, futureDto.TrainingModuleId);
        Assert.Equal("Liderazgo Distrital", futureDto.ModuleName);
        Assert.Equal("SCHEDULED", futureDto.Status);
        Assert.True(futureDto.IsRegistrationOpen);
        Assert.Equal(20, futureDto.Capacity);
        Assert.Equal(1, futureDto.EnrolledCount);
        Assert.True(futureDto.IsEditable);
        var block = Assert.Single(futureDto.Schedules);
        Assert.Equal(futureSchedule.Id, block.Id);
        Assert.Equal((short)1, block.PartNumber);
        Assert.Equal("Mañana", block.PartTitle);
        Assert.Equal(new DateOnly(2026, 12, 5), block.SessionDate);
        Assert.Equal(new TimeOnly(8, 30), block.StartTime);
        Assert.Equal(new TimeOnly(12, 30), block.EndTime);
        Assert.Equal(seed.FacilityA.Id, block.FacilityId);
        Assert.Equal("Casa Distrital", block.FacilityName);
        Assert.Equal("Salón 1", block.CustomLocation);
        Assert.NotNull(block.Instructor);
        Assert.Equal("INTERNAL", block.Instructor!.Type);
        Assert.Equal("Daniel Vargas", block.Instructor.FullName);

        Assert.False(result.Single(item => item.Id == finishedByTime.Id).IsEditable);
        Assert.False(result.Single(item => item.Id == closedSession.Id).IsEditable);
        Assert.False(result.Single(item => item.Id == cancelledSession.Id).IsEditable);
    }

    [Fact]
    public async Task UpdateSession_BeforeEnd_ShouldUpdateSchedulesLocationInstructorAndCapacityWhilePreservingEnrollments()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));

        var session = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 1, // PLANNED
            IsRegistrationOpen = true,
            Capacity = 10,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 5),
                    StartTime = new TimeOnly(8, 30),
                    EndTime = new TimeOnly(12, 30),
                    FacilityId = seed.FacilityA.Id,
                    CustomLocation = "Salón 1",
                },
            ],
            Enrollments =
            [
                new TrainingModuleEnrollment
                {
                    PersonId = seed.Enrolled1.Id,
                    EnrollmentSourceId = 1,
                },
                new TrainingModuleEnrollment
                {
                    PersonId = seed.Enrolled2.Id,
                    EnrollmentSourceId = 1,
                },
            ],
        };
        db.TrainingModuleSessions.Add(session);
        await db.SaveChangesAsync();

        var existingSchedule = session.Schedules.Single();
        var existingInstructor = new TrainingModuleInstructor
        {
            TrainingModuleScheduleId = existingSchedule.Id,
            InstructorType = InstructorType.Internal,
            PersonId = seed.InstructorUser.PersonId,
            UserId = seed.InstructorUser.Id,
        };
        db.TrainingModuleInstructors.Add(existingInstructor);
        await db.SaveChangesAsync();

        var handler = new UpdateTrainingModuleSessionCommandHandler(
            new TrainingModuleSessionRepository(db),
            clock
        );

        // 1. Cambia fecha, lugar, disertante a externo, agrega 2do bloque, y reduce cupo a 2 (== inscritos)
        var updated = await handler.HandleAsync(
            new UpdateTrainingModuleSessionCommand(
                session.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 6),
                            new TimeOnly(9, 0),
                            new TimeOnly(13, 0),
                            FacilityId: seed.FacilityB.Id,
                            PartNumber: 1,
                            CustomLocation: "Salón Principal",
                            Instructor: new WriteTrainingModuleInstructorDto(
                                "EXTERNAL",
                                ExternalName: "Lic. Patricia Gómez",
                                ExternalPhone: "70755511",
                                ExternalInstitution: "ASB"
                            ),
                            Id: existingSchedule.Id,
                            Modality: "IN_PERSON"
                        ),
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 7),
                            new TimeOnly(14, 0),
                            new TimeOnly(18, 0),
                            FacilityId: seed.FacilityB.Id,
                            PartNumber: 2,
                            Instructor: new WriteTrainingModuleInstructorDto(
                                "INTERNAL",
                                UserId: seed.InstructorUser.Id,
                                PersonId: seed.InstructorUser.PersonId
                            ),
                            Modality: "IN_PERSON"
                        ),
                    ],
                    IsRegistrationOpen: false
                )
                {
                    Capacity = 2,
                }
            )
        );

        Assert.Equal(2, updated.EnrolledCount);
        Assert.Equal(2, updated.Capacity);
        Assert.False(updated.IsRegistrationOpen);
        Assert.True(updated.IsEditable);
        Assert.Equal(2, updated.Schedules.Count);
        Assert.Equal(new DateOnly(2026, 12, 6), updated.Schedules[0].SessionDate);
        Assert.Equal("Campo Escuela", updated.Schedules[0].FacilityName);
        Assert.Equal("Salón Principal", updated.Schedules[0].CustomLocation);
        Assert.Equal("EXTERNAL", updated.Schedules[0].Instructor?.Type);
        Assert.Equal("Lic. Patricia Gómez", updated.Schedules[0].Instructor?.FullName);
        Assert.Equal("INTERNAL", updated.Schedules[1].Instructor?.Type);
        Assert.Equal("Daniel Vargas", updated.Schedules[1].Instructor?.FullName);

        // Inscripciones intactas en BD
        Assert.Equal(
            2,
            await db.TrainingModuleEnrollments.CountAsync(e =>
                e.TrainingModuleSessionId == session.Id
            )
        );

        // 2. Pasar cupo a null (sin límite) cuando CanExpandCapacity es true también funciona
        var unlimited = await handler.HandleAsync(
            new UpdateTrainingModuleSessionCommand(
                session.Id,
                new WriteTrainingModuleSessionDto([
                    new WriteTrainingModuleScheduleDto(
                        new DateOnly(2026, 12, 6),
                        new TimeOnly(9, 0),
                        new TimeOnly(13, 0),
                        FacilityId: seed.FacilityB.Id,
                        PartNumber: 1,
                        Instructor: new WriteTrainingModuleInstructorDto(
                            "EXTERNAL",
                            ExternalName: "Lic. Patricia Gómez",
                            ExternalPhone: "70755511"
                        ),
                        Id: updated.Schedules[0].Id,
                        Modality: "IN_PERSON"
                    ),
                ])
                {
                    Capacity = null,
                },
                CanExpandCapacity: true
            )
        );
        Assert.Null(unlimited.Capacity);
        Assert.Single(unlimited.Schedules);
    }

    [Fact]
    public async Task UpdateSession_MultiBlockWithPastFirstBlockAndFutureLastBlock_AllowsKeepingPastBlockAndRejectsPastModification()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        // 2026-12-01 10:00:00 -04:00
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));

        var session = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 1,
            IsRegistrationOpen = true,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 11, 29), // ya pasó
                    StartTime = new TimeOnly(8, 0),
                    EndTime = new TimeOnly(12, 0),
                },
                new TrainingModuleSchedule
                {
                    PartNumber = 2,
                    SessionDate = new DateOnly(2026, 12, 5), // aún futuro
                    StartTime = new TimeOnly(8, 0),
                    EndTime = new TimeOnly(12, 0),
                },
            ],
        };
        db.TrainingModuleSessions.Add(session);
        await db.SaveChangesAsync();

        var blocks = session.Schedules.OrderBy(s => s.PartNumber).ToArray();
        var handler = new UpdateTrainingModuleSessionCommandHandler(
            new TrainingModuleSessionRepository(db),
            clock
        );

        // Mantener bloque 1 pasado sin cambios de fecha/hora y editar bloque 2 futuro -> OK
        var updated = await handler.HandleAsync(
            new UpdateTrainingModuleSessionCommand(
                session.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 11, 29),
                            new TimeOnly(8, 0),
                            new TimeOnly(12, 0),
                            PartNumber: 1,
                            CustomLocation: "Detalle actualizado",
                            Id: blocks[0].Id,
                            Modality: "IN_PERSON"
                        ),
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 6),
                            new TimeOnly(9, 0),
                            new TimeOnly(13, 0),
                            PartNumber: 2,
                            Id: blocks[1].Id,
                            Modality: "IN_PERSON"
                        ),
                    ],
                    Instructor: TestInstructor.Common
                )
            )
        );
        Assert.Equal(new DateOnly(2026, 12, 6), updated.Schedules[1].SessionDate);

        // Modificar bloque 2 a una fecha pasada -> 400 RequestValidationException
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new UpdateTrainingModuleSessionCommand(
                    session.Id,
                    new WriteTrainingModuleSessionDto(
                        [
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 11, 29),
                                new TimeOnly(8, 0),
                                new TimeOnly(12, 0),
                                PartNumber: 1,
                                Id: blocks[0].Id,
                                Modality: "IN_PERSON"
                            ),
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 11, 30),
                                new TimeOnly(9, 0),
                                new TimeOnly(13, 0),
                                PartNumber: 2,
                                Id: blocks[1].Id,
                                Modality: "IN_PERSON"
                            ),
                        ],
                        Instructor: TestInstructor.Common
                    )
                )
            )
        );

        // Quitar bloque 2 dejando solo el bloque 1 pasado (EndsAt <= now) -> 400 RequestValidationException
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new UpdateTrainingModuleSessionCommand(
                    session.Id,
                    new WriteTrainingModuleSessionDto(
                        [
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 11, 29),
                                new TimeOnly(8, 0),
                                new TimeOnly(12, 0),
                                PartNumber: 1,
                                Id: blocks[0].Id,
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
    public async Task UpdateSession_WhenCapacityBelowEnrolledCount_ShouldThrowInvalidOperationException()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));

        var session = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 1,
            Capacity = 10,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 5),
                    StartTime = new TimeOnly(8, 30),
                    EndTime = new TimeOnly(12, 30),
                },
            ],
            Enrollments =
            [
                new TrainingModuleEnrollment
                {
                    PersonId = seed.Enrolled1.Id,
                    EnrollmentSourceId = 1,
                },
                new TrainingModuleEnrollment
                {
                    PersonId = seed.Enrolled2.Id,
                    EnrollmentSourceId = 1,
                },
            ],
        };
        db.TrainingModuleSessions.Add(session);
        await db.SaveChangesAsync();

        var handler = new UpdateTrainingModuleSessionCommandHandler(
            new TrainingModuleSessionRepository(db),
            clock
        );

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateTrainingModuleSessionCommand(
                    session.Id,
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
                        Capacity = 1,
                    }
                )
            )
        );
        Assert.Contains("inscritos", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("FINISHED_AT_END")]
    [InlineData("AFTER_END")]
    [InlineData("CLOSED")]
    [InlineData("CANCELLED")]
    public async Task UpdateAndExpandCapacity_WhenImmutable_ShouldThrowInvalidOperationException(
        string scenario
    )
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);

        // Fin del bloque: 2026-12-01 12:00:00 -04:00 (16:00:00Z)
        var nowUtc = scenario switch
        {
            "FINISHED_AT_END" => new DateTimeOffset(2026, 12, 1, 16, 0, 0, TimeSpan.Zero),
            "AFTER_END" => new DateTimeOffset(2026, 12, 1, 16, 0, 1, TimeSpan.Zero),
            _ => new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero),
        };
        short statusId = scenario switch
        {
            "CLOSED" => 3,
            "CANCELLED" => 4,
            _ => 2,
        };

        var session = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = statusId,
            Capacity = 10,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 1),
                    StartTime = new TimeOnly(8, 0),
                    EndTime = new TimeOnly(12, 0),
                },
            ],
        };
        db.TrainingModuleSessions.Add(session);
        await db.SaveChangesAsync();

        var clock = new FixedTimeProvider(nowUtc);
        var repo = new TrainingModuleSessionRepository(db);
        var updateHandler = new UpdateTrainingModuleSessionCommandHandler(repo, clock);
        var expandHandler = new ExpandTrainingModuleSessionCapacityCommandHandler(repo, clock);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            updateHandler.HandleAsync(
                new UpdateTrainingModuleSessionCommand(
                    session.Id,
                    new WriteTrainingModuleSessionDto(
                        [
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 12, 10),
                                new TimeOnly(8, 0),
                                new TimeOnly(12, 0),
                                Modality: "IN_PERSON"
                            ),
                        ],
                        Instructor: TestInstructor.Common
                    )
                    {
                        Capacity = 20,
                    }
                )
            )
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            expandHandler.HandleAsync(session.Id, 20)
        );
    }

    [Fact]
    public async Task CancelSession_BeforeEnd_ShouldTransitionToCancelledCloseRegistrationAndRecordStatusHistory()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var currentUser = new StubCurrentUser(seed.InstructorUser.Id);

        var session = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 1, // PLANNED
            IsRegistrationOpen = true,
            Capacity = 20,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 5),
                    StartTime = new TimeOnly(8, 30),
                    EndTime = new TimeOnly(12, 30),
                },
            ],
        };
        db.TrainingModuleSessions.Add(session);
        await db.SaveChangesAsync();

        var repo = new TrainingModuleSessionRepository(db);
        var handler = new CancelTrainingModuleSessionCommandHandler(repo, currentUser, clock);

        var result = await handler.HandleAsync(
            new CancelTrainingModuleSessionCommand(
                session.Id,
                "  Falta de disponibilidad de sede  "
            )
        );

        Assert.Equal("CANCELLED", result.Status);
        Assert.False(result.IsRegistrationOpen);
        Assert.False(result.IsEditable);

        var history = await db
            .TrainingModuleSessionStatusHistories.Include(h => h.Status)
            .SingleAsync(h => h.TrainingModuleSessionId == session.Id);
        Assert.Equal("CANCELLED", history.Status.Code);
        Assert.Equal(seed.InstructorUser.Id, history.ChangedByUserId);
        Assert.Equal("Falta de disponibilidad de sede", history.Reason);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, history.ChangedAt);
    }

    [Theory]
    [InlineData("FINISHED_AT_END")]
    [InlineData("AFTER_END")]
    [InlineData("CLOSED")]
    [InlineData("CANCELLED")]
    public async Task CancelSession_WhenFinishedClosedOrAlreadyCancelled_ShouldThrowInvalidOperationException(
        string scenario
    )
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);

        var nowUtc = scenario switch
        {
            "FINISHED_AT_END" => new DateTimeOffset(2026, 12, 1, 16, 0, 0, TimeSpan.Zero),
            "AFTER_END" => new DateTimeOffset(2026, 12, 1, 16, 0, 1, TimeSpan.Zero),
            _ => new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero),
        };
        short statusId = scenario switch
        {
            "CLOSED" => 3,
            "CANCELLED" => 4,
            _ => 2,
        };

        var session = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = statusId,
            IsRegistrationOpen = true,
            Capacity = 10,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 1),
                    StartTime = new TimeOnly(8, 0),
                    EndTime = new TimeOnly(12, 0),
                },
            ],
        };
        db.TrainingModuleSessions.Add(session);
        await db.SaveChangesAsync();

        var repo = new TrainingModuleSessionRepository(db);
        var handler = new CancelTrainingModuleSessionCommandHandler(
            repo,
            new StubCurrentUser(seed.InstructorUser.Id),
            new FixedTimeProvider(nowUtc)
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new CancelTrainingModuleSessionCommand(session.Id, "Motivo"))
        );
    }

    [Fact]
    public async Task CancelSession_WhenReasonExceeds255Chars_ShouldThrowRequestValidationException()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var session = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 1,
            IsRegistrationOpen = true,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 5),
                    StartTime = new TimeOnly(8, 30),
                    EndTime = new TimeOnly(12, 30),
                },
            ],
        };
        db.TrainingModuleSessions.Add(session);
        await db.SaveChangesAsync();

        var handler = new CancelTrainingModuleSessionCommandHandler(
            new TrainingModuleSessionRepository(db),
            new StubCurrentUser(null),
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero))
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CancelTrainingModuleSessionCommand(session.Id, new string('a', 256))
            )
        );
    }

    [Fact]
    public async Task UpdateSession_EnforcesCanExpandCapacityOnFiniteFacility()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var session = new TrainingModuleSession
        {
            TrainingModuleId = seed.Module.Id,
            TrainingModuleSessionStatusId = 1,
            IsRegistrationOpen = true,
            Capacity = 10,
            Schedules =
            [
                new TrainingModuleSchedule
                {
                    PartNumber = 1,
                    SessionDate = new DateOnly(2026, 12, 5),
                    StartTime = new TimeOnly(8, 30),
                    EndTime = new TimeOnly(12, 30),
                    FacilityId = seed.FacilityA.Id, // cap 25
                },
            ],
        };
        db.TrainingModuleSessions.Add(session);
        await db.SaveChangesAsync();

        var blockId = session.Schedules.Single().Id;
        var handler = new UpdateTrainingModuleSessionCommandHandler(
            new TrainingModuleSessionRepository(db),
            clock
        );

        await Assert.ThrowsAsync<CapacityPermissionException>(() =>
            handler.HandleAsync(
                new UpdateTrainingModuleSessionCommand(
                    session.Id,
                    new WriteTrainingModuleSessionDto(
                        [
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 12, 5),
                                new TimeOnly(8, 30),
                                new TimeOnly(12, 30),
                                FacilityId: seed.FacilityA.Id,
                                Id: blockId,
                                Modality: "IN_PERSON"
                            ),
                        ],
                        Instructor: TestInstructor.Common
                    )
                    {
                        Capacity = 26,
                    },
                    CanExpandCapacity: false
                )
            )
        );

        await Assert.ThrowsAsync<CapacityPermissionException>(() =>
            handler.HandleAsync(
                new UpdateTrainingModuleSessionCommand(
                    session.Id,
                    new WriteTrainingModuleSessionDto(
                        [
                            new WriteTrainingModuleScheduleDto(
                                new DateOnly(2026, 12, 5),
                                new TimeOnly(8, 30),
                                new TimeOnly(12, 30),
                                FacilityId: seed.FacilityA.Id,
                                Id: blockId,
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
            )
        );

        // Sin sede con tope finito, incluso CanExpandCapacity=false puede quitar límite
        var virtualUpdated = await handler.HandleAsync(
            new UpdateTrainingModuleSessionCommand(
                session.Id,
                new WriteTrainingModuleSessionDto(
                    [
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 5),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            CustomLocation: "Virtual",
                            Id: blockId,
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
        Assert.Null(virtualUpdated.Capacity);
    }

    private sealed record SeedContext(
        TrainingModule Module,
        User InstructorUser,
        Person Enrolled1,
        Person Enrolled2,
        Facility FacilityA,
        Facility FacilityB
    );

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubCurrentUser(long? id) : DSC.Application.Interfaces.ICurrentUser
    {
        public long? Id => id;
        public long? PersonId => id;
        public string? Username => null;
        public string? Email => null;
        public IEnumerable<string> Roles => [];
        public bool IsAuthenticated => id.HasValue;

        public bool IsInRole(string role) => false;
    }
}
