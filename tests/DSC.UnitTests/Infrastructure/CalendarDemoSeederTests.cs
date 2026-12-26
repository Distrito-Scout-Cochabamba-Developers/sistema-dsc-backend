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

        await RunAsync(db, Afternoon);

        var sessions = await LoadUpcomingAsync(db, Afternoon);
        Assert.Equal(Afternoon.AddHours(1).AddSeconds(-40), sessions.Min(FirstStart));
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

        var sessions = await LoadUpcomingAsync(db, now);
        Assert.All(
            sessions.SelectMany(s => s.Schedules),
            b => Assert.True(b.EndTime - b.StartTime >= TimeSpan.FromMinutes(15))
        );
        Assert.All(sessions, s => Assert.True(FirstStart(s) >= now.AddMinutes(30)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 40)]
    [InlineData(2, 10)]
    [InlineData(15, 20)]
    [InlineData(23, 58)]
    public async Task Seed_LeavesModulesReadyToTakeAttendance(int hour, int minute)
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var db = lease.Context;
        await PrepareAsync(db);
        var now = new DateTimeOffset(2026, 12, 25, hour, minute, 20, Bolivia);
        var speaker = await db
            .Users.Where(u => u.Username == "demo.disertante")
            .Select(u => u.PersonId)
            .SingleAsync();

        await RunAsync(db, now);

        var started = (await LoadAsync(db)).Where(s => FirstStart(s) <= now).ToList();
        Assert.All(
            started,
            s =>
            {
                Assert.NotEmpty(s.Enrollments);
                Assert.DoesNotContain(s.Enrollments, e => s.IsTaughtBy(e.PersonId));
                Assert.All(s.Schedules, b => Assert.Null(b.AttendanceList));
                Assert.All(s.Schedules, b => Assert.True(b.EndTime > b.StartTime));
            }
        );
        var running = started.Where(s => LastEnd(s) > now).ToList();
        Assert.Equal(2, running.Count);
        Assert.Single(running, s => s.IsTaughtBy(speaker));
        var finished = Assert.Single(started, s => LastEnd(s) <= now);
        Assert.True(finished.IsTaughtBy(speaker));
    }

    private static DateTimeOffset FirstStart(TrainingModuleSession session) =>
        session.Schedules.Min(b => new DateTimeOffset(
            b.SessionDate.ToDateTime(b.StartTime),
            Bolivia
        ));

    private static DateTimeOffset LastEnd(TrainingModuleSession session) =>
        session.Schedules.Max(b => new DateTimeOffset(
            b.SessionDate.ToDateTime(b.EndTime),
            Bolivia
        ));

    private static async Task RunAsync(ScoutDbContext db, DateTimeOffset now)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await CalendarDemoSeeder.SeedAsync(db, now);
        await transaction.CommitAsync();
        db.ChangeTracker.Clear();
    }

    private static Task<List<TrainingModuleSession>> LoadAsync(ScoutDbContext db) =>
        db
            .TrainingModuleSessions.Include(s => s.Status)
            .Include(s => s.Enrollments)
            .Include(s => s.Schedules)
                .ThenInclude(b => b.AttendanceList)
            .Include(s => s.Schedules)
                .ThenInclude(b => b.Instructor)
            .AsSplitQuery()
            .ToListAsync();

    private static async Task<List<TrainingModuleSession>> LoadUpcomingAsync(
        ScoutDbContext db,
        DateTimeOffset now
    ) => (await LoadAsync(db)).Where(s => FirstStart(s) > now).ToList();

    private static async Task<User> PrepareAsync(ScoutDbContext db)
    {
        await TrainingCatalogSeeder.SeedAsync(db);
        await CalendarCatalogSeeder.SeedAsync(db, includeExamples: false);
        var personStatus =
            await db.PersonStatuses.FirstOrDefaultAsync(s => s.Code == "ACTIVE")
            ?? new PersonStatus { Code = "ACTIVE", Name = "Activa" };
        var userStatus =
            await db.UserStatuses.FirstOrDefaultAsync(s => s.Code == "ACTIVE")
            ?? new UserStatus { Code = "ACTIVE", Name = "Activo" };
        var users = new[] { "revisa.interfaz", "demo.disertante", "demo.dirigente" }
            .Select(
                (username, index) =>
                    new User
                    {
                        Username = username,
                        Email = $"{username}@example.invalid",
                        Password = "sin-uso",
                        UserStatus = userStatus,
                        Person = new Person
                        {
                            IdCard = $"123456{index}",
                            FirstName = "Revisa",
                            FirstLastName = "Interfaz",
                            PersonStatus = personStatus,
                            FormationCondition = FormationConditionCodes.Leader,
                        },
                    }
            )
            .ToArray();
        foreach (var user in users)
        {
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }
        return users[0];
    }
}
