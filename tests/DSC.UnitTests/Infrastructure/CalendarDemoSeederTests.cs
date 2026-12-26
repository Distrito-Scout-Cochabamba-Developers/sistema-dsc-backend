using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Infrastructure.Persistence;
using DSC.Seeder;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 4")]
public class CalendarDemoSeederTests(RequirementsPostgres postgres)
{
    private static readonly DateTimeOffset Afternoon = new(2026, 12, 25, 15, 20, 40, Bolivia);
    private static TimeSpan Bolivia => TrainingModuleSession.BoliviaOffset;

    [Fact]
    public async Task Seed_StartsOneHourFromNowAndCoversEveryVisibleState()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var db = lease.Context;
        var account = await PrepareAsync(db);

        var created = await RunAsync(db, Afternoon);

        var sessions = await LoadAsync(db);
        Assert.Equal(created, sessions.Count);
        Assert.Equal(Afternoon.AddHours(1).AddSeconds(-40), sessions.Min(FirstStart));
        Assert.All(sessions, s => Assert.True(FirstStart(s) > Afternoon));
        var blocks = sessions.Select(s => s.GetEnrollmentBlock(Afternoon)).ToHashSet();
        Assert.Superset(
            new HashSet<EnrollmentBlock?>
            {
                null,
                EnrollmentBlock.Full,
                EnrollmentBlock.RegistrationClosed,
                EnrollmentBlock.Cancelled,
            },
            blocks
        );
        Assert.Contains(sessions, s => s.Capacity - s.Enrollments.Count == 1);
        Assert.Contains(sessions, s => !s.IsCancelled && s.Schedules.Any(b => b.IsCancelled));
        Assert.Contains(
            sessions,
            s => s.Schedules.GroupBy(b => b.SessionDate).Any(day => day.Count() > 1)
        );
        Assert.Contains(
            sessions,
            s =>
                s.Enrollments.Any(e => e.PersonId == account.PersonId)
                && s.GetEnrollmentCancellationBlock(Afternoon) is null
        );
        Assert.Contains(sessions, s => s.IsTaughtBy(account.PersonId));
        Assert.All(
            sessions,
            s => Assert.DoesNotContain(s.Enrollments, e => s.IsTaughtBy(e.PersonId))
        );
    }

    [Theory]
    [InlineData(21, 50)]
    [InlineData(22, 50)]
    [InlineData(23, 30)]
    public async Task Seed_NearMidnight_KeepsEverySessionWithinItsDay(int hour, int minute)
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var db = lease.Context;
        await PrepareAsync(db);
        var now = new DateTimeOffset(2026, 12, 25, hour, minute, 0, Bolivia);

        await RunAsync(db, now);

        var sessions = await LoadAsync(db);
        Assert.All(
            sessions.SelectMany(s => s.Schedules),
            b => Assert.True(b.EndTime - b.StartTime >= TimeSpan.FromMinutes(15))
        );
        Assert.All(sessions, s => Assert.True(FirstStart(s) >= now.AddMinutes(30)));
    }

    [Fact]
    public async Task Rerun_ReplacesOnlyItsOwnSessions()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var db = lease.Context;
        await PrepareAsync(db);
        await CalendarCatalogSeeder.SeedAsync(db);
        var others = await db.TrainingModuleSessions.Select(s => s.Id).ToListAsync();
        var created = await RunAsync(db, Afternoon);
        var attended = await db
            .TrainingModuleSchedules.Include(b => b.Session.Status)
            .Include(b => b.Session.Enrollments)
            .Where(b => b.Session.StatusHistories.Any(h => h.Reason == CalendarDemoSeeder.Marker))
            .OrderBy(b => b.Id)
            .FirstAsync();
        db.AttendanceLists.Add(
            AttendanceList.Record(
                attended,
                [],
                (await db.Users.FirstAsync()).Id,
                Afternoon.UtcDateTime,
                attended.SessionDate
            )
        );
        await db.SaveChangesAsync();
        var people = await db.Persons.CountAsync();

        var later = Afternoon.AddDays(3);
        await RunAsync(db, later);

        var sessions = await LoadAsync(db);
        Assert.Equal(created + 1, sessions.Count);
        Assert.Contains(sessions, s => s.Id == attended.TrainingModuleSessionId);
        Assert.All(
            sessions.Where(s => s.Id != attended.TrainingModuleSessionId),
            s => Assert.True(FirstStart(s) > later)
        );
        Assert.Equal(
            others.Count,
            await db.TrainingModuleSessions.CountAsync(s => others.Contains(s.Id))
        );
        Assert.Equal(people, await db.Persons.CountAsync());
    }

    [Fact]
    public async Task Command_RunsWithoutPasswordAndKeepsAccounts()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var db = lease.Context;
        await PrepareAsync(db);
        var started = DateTimeOffset.UtcNow;

        await DemoSeederTests.RunSeeder(db, AppContext.BaseDirectory, "--demo-modulos");

        db.ChangeTracker.Clear();
        Assert.InRange(
            (await LoadAsync(db)).Min(FirstStart),
            started.AddMinutes(30),
            DateTimeOffset.UtcNow.AddMinutes(61)
        );
        Assert.Equal(1, await db.Users.CountAsync());
    }

    private static DateTimeOffset FirstStart(TrainingModuleSession session) =>
        session.Schedules.Min(b => new DateTimeOffset(
            b.SessionDate.ToDateTime(b.StartTime),
            Bolivia
        ));

    private static async Task<int> RunAsync(ScoutDbContext db, DateTimeOffset now)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var created = await CalendarDemoSeeder.SeedAsync(db, now);
        await transaction.CommitAsync();
        db.ChangeTracker.Clear();
        return created;
    }

    private static Task<List<TrainingModuleSession>> LoadAsync(ScoutDbContext db) =>
        db
            .TrainingModuleSessions.Include(s => s.Status)
            .Include(s => s.Enrollments)
            .Include(s => s.Schedules)
                .ThenInclude(b => b.AttendanceList)
            .Include(s => s.Schedules)
                .ThenInclude(b => b.Instructor)
            .Where(s => s.StatusHistories.Any(h => h.Reason == CalendarDemoSeeder.Marker))
            .AsSplitQuery()
            .ToListAsync();

    private static async Task<User> PrepareAsync(ScoutDbContext db)
    {
        await TrainingCatalogSeeder.SeedAsync(db);
        var personStatus = await db.PersonStatuses.FirstOrDefaultAsync(s => s.Code == "ACTIVE");
        var userStatus = await db.UserStatuses.FirstOrDefaultAsync(s => s.Code == "ACTIVE");
        var user = new User
        {
            Username = "revisa.interfaz",
            Email = "revisa.interfaz@example.invalid",
            Password = "sin-uso",
            UserStatus = userStatus ?? new UserStatus { Code = "ACTIVE", Name = "Activo" },
            Person = new Person
            {
                IdCard = "1234567",
                FirstName = "Revisa",
                FirstLastName = "Interfaz",
                PersonStatus =
                    personStatus ?? new PersonStatus { Code = "ACTIVE", Name = "Activa" },
                FormationCondition = FormationConditionCodes.Leader,
            },
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }
}
