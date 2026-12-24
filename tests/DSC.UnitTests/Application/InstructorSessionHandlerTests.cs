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

public class InstructorSessionHandlerTests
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

    private static async Task<SeedData> SeedAsync(ScoutDbContext db)
    {
        var activePerson = new PersonStatus
        {
            Id = 1,
            Code = "ACTIVE",
            Name = "Activo",
        };
        db.PersonStatuses.Add(activePerson);

        var activeStatus = new UserStatus
        {
            Id = 1,
            Code = "ACTIVE",
            Name = "Activo",
        };
        var inactiveStatus = new UserStatus
        {
            Id = 2,
            Code = "INACTIVE",
            Name = "Inactivo",
        };
        db.UserStatuses.AddRange(activeStatus, inactiveStatus);

        var caeRole = new Role
        {
            Id = 1,
            Code = "ADULT_RESOURCES_COORDINATOR",
            Name = "CAE",
            IsActive = true,
        };
        var leaderRole = new Role
        {
            Id = 2,
            Code = "SCOUT_LEADER",
            Name = "Dirigente",
            IsActive = true,
        };
        db.Roles.AddRange(caeRole, leaderRole);

        var today = new DateOnly(2026, 12, 1);

        var danielUser = new User
        {
            Username = "daniel.vargas",
            Email = "daniel.vargas@example.test",
            Password = "hash",
            UserStatus = activeStatus,
            Person = new Person
            {
                IdCard = "9000005",
                FirstName = "Daniel",
                FirstLastName = "Vargas",
                PersonStatus = activePerson,
                FormationCondition = "LEADER",
            },
            UserRoles = [new UserRole { Role = caeRole, ValidFrom = today }],
        };

        var anaUser = new User
        {
            Username = "ana.laura",
            Email = "ana.laura@example.test",
            Password = "hash",
            UserStatus = activeStatus,
            Person = new Person
            {
                IdCard = "9000008",
                FirstName = "Ana",
                MiddleName = "Laura",
                FirstLastName = "Perez",
                PersonStatus = activePerson,
            },
            UserRoles = [new UserRole { Role = leaderRole, ValidFrom = today }],
        };

        var inactiveUser = new User
        {
            Username = "carlos.inactivo",
            Email = "carlos@example.test",
            Password = "hash",
            UserStatus = inactiveStatus,
            Person = new Person
            {
                IdCard = "9000099",
                FirstName = "Carlos",
                FirstLastName = "Inactivo",
                PersonStatus = activePerson,
            },
        };

        var roverWithAccount = new User
        {
            Username = "mario.rover",
            Email = "mario@example.test",
            Password = "hash",
            UserStatus = activeStatus,
            Person = new Person
            {
                IdCard = "7000002",
                FirstName = "Mario",
                FirstLastName = "RoverCuenta",
                PersonStatus = activePerson,
                FormationCondition = "ROVER",
            },
        };

        var roverWithoutAccount = new Person
        {
            IdCard = "7000001",
            FirstName = "Luis",
            FirstLastName = "Rover",
            PersonStatus = activePerson,
            FormationCondition = "ROVER",
        };

        db.Users.AddRange(danielUser, anaUser, inactiveUser, roverWithAccount);
        db.Persons.Add(roverWithoutAccount);
        db.TrainingLines.Add(new TrainingLine(1, "AE", "Adultos en el Escultismo"));
        var module = new TrainingModule
        {
            Name = "Liderazgo",
            ModuleLines = [new TrainingModuleLine { TrainingLineId = 1 }],
        };
        db.TrainingModules.Add(module);
        await db.SaveChangesAsync();

        return new SeedData(
            module,
            danielUser,
            anaUser,
            inactiveUser,
            roverWithAccount,
            roverWithoutAccount
        );
    }

    [Fact]
    public async Task SearchInternalInstructors_ReturnsOnlyActiveNonRoverUsersMatchingQuery()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var handler = new SearchInternalInstructorsQueryHandler(
            new TrainingModuleSessionRepository(db),
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero))
        );

        var byName = await handler.HandleAsync(new SearchInternalInstructorsQuery("vargas"));
        var daniel = Assert.Single(byName);
        Assert.Equal(seed.DanielUser.Id, daniel.UserId);
        Assert.Equal(seed.DanielUser.PersonId, daniel.PersonId);
        Assert.Equal("Daniel Vargas", daniel.FullName);
        Assert.Equal("daniel.vargas@example.test", daniel.Email);
        Assert.Equal(["ADULT_RESOURCES_COORDINATOR"], daniel.Roles);

        var byCi = await handler.HandleAsync(new SearchInternalInstructorsQuery("9000008"));
        var ana = Assert.Single(byCi);
        Assert.Equal("Ana Laura Perez", ana.FullName);

        Assert.Empty(await handler.HandleAsync(new SearchInternalInstructorsQuery("inactivo")));
        Assert.Empty(await handler.HandleAsync(new SearchInternalInstructorsQuery("rover")));
    }

    [Fact]
    public async Task Create_WithInternalActiveInstructor_PersistsInstructorAndProjectsCalendarDto()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        var result = await handler.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                seed.Module.Id,
                new WriteTrainingModuleSessionDto([
                    new WriteTrainingModuleScheduleDto(
                        new DateOnly(2026, 12, 5),
                        new TimeOnly(8, 30),
                        new TimeOnly(12, 30),
                        PartNumber: 1,
                        Instructor: new WriteTrainingModuleInstructorDto(
                            "INTERNAL",
                            UserId: seed.DanielUser.Id
                        ),
                        Modality: "IN_PERSON"
                    ),
                ])
            )
        );

        Assert.NotNull(result.Instructor);
        Assert.Equal("INTERNAL", result.Instructor!.Type);
        Assert.Equal("Daniel Vargas", result.Instructor.FullName);
        Assert.Equal(seed.DanielUser.Id, result.Instructor.UserId);
        Assert.Equal(seed.DanielUser.PersonId, result.Instructor.PersonId);
        Assert.Null(result.Instructor.Phone);
        Assert.Null(result.Instructor.Institution);
        Assert.Single(result.Instructors!);

        var persisted = await db.TrainingModuleInstructors.SingleAsync();
        Assert.Equal(InstructorType.Internal, persisted.InstructorType);
        Assert.Equal(seed.DanielUser.Id, persisted.UserId);
        Assert.Equal(seed.DanielUser.PersonId, persisted.PersonId);
        Assert.NotNull(persisted.TrainingModuleScheduleId);
    }

    [Fact]
    public async Task Create_WithExternalInstructorsPerBlock_PersistsNamePhoneAndOptionalInstitution()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        var result = await handler.HandleAsync(
            new CreateTrainingModuleSessionCommand(
                seed.Module.Id,
                new WriteTrainingModuleSessionDto([
                    new WriteTrainingModuleScheduleDto(
                        new DateOnly(2026, 12, 5),
                        new TimeOnly(8, 30),
                        new TimeOnly(12, 30),
                        PartNumber: 1,
                        Instructor: new WriteTrainingModuleInstructorDto(
                            "EXTERNAL",
                            ExternalName: "  Dra. Elena Morales  ",
                            ExternalPhone: " 70712345 ",
                            ExternalInstitution: " Cruz Roja Boliviana "
                        ),
                        Modality: "IN_PERSON"
                    ),
                    new WriteTrainingModuleScheduleDto(
                        new DateOnly(2026, 12, 6),
                        new TimeOnly(14, 0),
                        new TimeOnly(18, 0),
                        PartNumber: 2,
                        Instructor: new WriteTrainingModuleInstructorDto(
                            "EXTERNAL",
                            ExternalName: "Ing. Marco Quispe",
                            ExternalPhone: "71799999",
                            ExternalInstitution: "   "
                        ),
                        Modality: "IN_PERSON"
                    ),
                ])
            )
        );

        Assert.NotNull(result.Instructors);
        Assert.Equal(2, result.Instructors!.Count);

        var first = result.Instructors[0];
        Assert.Equal("EXTERNAL", first.Type);
        Assert.Equal("Dra. Elena Morales", first.FullName);
        Assert.Equal("70712345", first.Phone);
        Assert.Equal("Cruz Roja Boliviana", first.Institution);
        Assert.Null(first.PersonId);
        Assert.Null(first.UserId);
        Assert.Equal((short)1, first.PartNumber);

        var second = result.Instructors[1];
        Assert.Equal("EXTERNAL", second.Type);
        Assert.Equal("Ing. Marco Quispe", second.FullName);
        Assert.Equal("71799999", second.Phone);
        Assert.Null(second.Institution);
        Assert.Equal((short)2, second.PartNumber);
    }

    [Fact]
    public async Task Create_WithInactiveMissingOrRoverInstructor_ThrowsRequestValidationException()
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        WriteTrainingModuleSessionDto MakeDto(WriteTrainingModuleInstructorDto instructor) =>
            new([
                new WriteTrainingModuleScheduleDto(
                    new DateOnly(2026, 12, 5),
                    new TimeOnly(8, 30),
                    new TimeOnly(12, 30),
                    Instructor: instructor,
                    Modality: "IN_PERSON"
                ),
            ]);

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    seed.Module.Id,
                    MakeDto(
                        new WriteTrainingModuleInstructorDto(
                            "INTERNAL",
                            UserId: seed.InactiveUser.Id
                        )
                    )
                )
            )
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    seed.Module.Id,
                    MakeDto(new WriteTrainingModuleInstructorDto("INTERNAL", UserId: 999999))
                )
            )
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    seed.Module.Id,
                    MakeDto(
                        new WriteTrainingModuleInstructorDto(
                            "INTERNAL",
                            PersonId: seed.RoverWithoutAccount.Id
                        )
                    )
                )
            )
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    seed.Module.Id,
                    MakeDto(
                        new WriteTrainingModuleInstructorDto(
                            "INTERNAL",
                            UserId: seed.RoverWithAccount.Id
                        )
                    )
                )
            )
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    seed.Module.Id,
                    MakeDto(
                        new WriteTrainingModuleInstructorDto(
                            "INTERNAL",
                            UserId: seed.DanielUser.Id,
                            ExternalName: "No debe venir"
                        )
                    )
                )
            )
        );
    }

    [Theory]
    [InlineData("EXTERNAL", null, "70712345", null)]
    [InlineData("EXTERNAL", "   ", "70712345", null)]
    [InlineData("EXTERNAL", "Elena Morales", null, null)]
    [InlineData("EXTERNAL", "Elena Morales", "   ", null)]
    [InlineData("UNKNOWN", null, null, null)]
    public async Task Create_WithIncompleteExternalOrInvalidType_ThrowsRequestValidationException(
        string type,
        string? name,
        string? phone,
        long? userId
    )
    {
        using var db = CreateDb();
        var seed = await SeedAsync(db);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero));
        var handler = new CreateTrainingModuleSessionCommandHandler(
            new TrainingModuleRepository(db),
            new TrainingModuleSessionRepository(db),
            clock
        );

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            handler.HandleAsync(
                new CreateTrainingModuleSessionCommand(
                    seed.Module.Id,
                    new WriteTrainingModuleSessionDto([
                        new WriteTrainingModuleScheduleDto(
                            new DateOnly(2026, 12, 5),
                            new TimeOnly(8, 30),
                            new TimeOnly(12, 30),
                            Instructor: new WriteTrainingModuleInstructorDto(
                                type,
                                UserId: userId,
                                ExternalName: name,
                                ExternalPhone: phone
                            ),
                            Modality: "IN_PERSON"
                        ),
                    ])
                )
            )
        );
    }

    private sealed record SeedData(
        TrainingModule Module,
        User DanielUser,
        User AnaUser,
        User InactiveUser,
        User RoverWithAccount,
        Person RoverWithoutAccount
    );

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
