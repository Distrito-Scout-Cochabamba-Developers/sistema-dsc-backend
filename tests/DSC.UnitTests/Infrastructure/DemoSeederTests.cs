using System.Diagnostics;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Services;
using DSC.Infrastructure;
using DSC.Infrastructure.Persistence;
using DSC.Seeder;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 4")]
public class DemoSeederTests(RequirementsPostgres postgres)
{
    [Fact]
    public async Task Demo_ReplacesExistingDataWithPlayableScenarios()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var root = Directory.CreateTempSubdirectory("dsc-demo-");
        try
        {
            var password = Guid.NewGuid().ToString();
            await AddPreviousGroupAsync(lease.Context);
            await RunSeeder(lease.Context, root.FullName, password, "--demo");
            await RunSeeder(lease.Context, root.FullName, password, "--demo");
            // Conexión nueva: los tipos enum cambian de OID al recrear la base.
            await using var db = postgres.Open(lease.Context.Database.GetConnectionString()!);
            Assert.False(await db.ScoutGroups.AnyAsync(g => g.Name == PreviousGroup));
            var withoutLeader = await db
                .Users.Where(u =>
                    u.Person.ScoutLeader == null
                    || u.Person.FormationCondition != FormationConditionCodes.Leader
                )
                .Select(u => u.Username)
                .ToListAsync();
            Assert.Equal(["demo.rover"], withoutLeader);
            Assert.False(
                await db.ScoutLeaders.AnyAsync(l => l.Person.User!.Username == "demo.rover")
            );
            var now = DateTimeOffset.UtcNow.ToOffset(TrainingModuleSession.BoliviaOffset);
            Assert.True(
                await db.TrainingModuleSchedules.AnyAsync(s =>
                    s.AttendanceList == null
                    && s.Session.Enrollments.Any()
                    && s.Instructor!.User!.Username == "demo.disertante"
                    && s.SessionDate == DateOnly.FromDateTime(now.DateTime)
                    && s.StartTime <= TimeOnly.FromDateTime(now.DateTime)
                )
            );
            var today = DateOnly.FromDateTime(
                DateTimeOffset.UtcNow.ToOffset(TrainingModuleSession.BoliviaOffset).DateTime
            );
            Assert.Equal(11, await db.Roles.CountAsync());
            Assert.Equal(20, await db.Users.CountAsync(u => u.Username.StartsWith("demo.")));
            var admin = await db
                .Users.Include(u => u.UserRoles)
                    .ThenInclude(r => r.Role)
                .SingleAsync(u => u.Username == "demo.admin");
            Assert.Equal(["ADMIN"], admin.GetActiveRoleCodes(today));
            Assert.True(new BCryptPasswordHasher().Verify(password, admin.Password));
            var leader = await db
                .Persons.Include(p => p.Affiliations)
                .SingleAsync(p => p.User!.Username == "demo.dirigente");
            Assert.Equal(2, leader.Affiliations.Count);
            Assert.Single(leader.Affiliations, a => a.IsCurrent);
            var rover = await db
                .Persons.Include(p => p.User)
                .Include(p => p.ScoutLeader)
                .SingleAsync(p => p.IdCard == "99001007");
            Assert.Null(rover.User);
            Assert.Null(rover.ScoutLeader);
            Assert.True(
                await db.ModuleApprovals.AnyAsync(a =>
                    a.Enrollment.PersonId == rover.Id && !a.Enrollment.HadAccount && a.Approved
                )
            );
            Assert.True(
                await db.ModuleApprovals.AnyAsync(a =>
                    a.Enrollment.PersonId == leader.Id && !a.Approved
                )
            );
            Assert.True(await db.AttendanceCorrections.AnyAsync());

            var offerings = await db
                .TrainingModuleSessions.Include(s => s.Schedules)
                    .ThenInclude(s => s.AttendanceList)
                .Include(s => s.Enrollments)
                .AsSplitQuery()
                .Where(s => s.Capacity == 2)
                .ToListAsync();
            var open = Assert.Single(offerings, s => s.Enrollments.Count == 1);
            Assert.Null(open.GetEnrollmentBlock(DateTimeOffset.UtcNow));
            Assert.Contains(
                offerings,
                s => s.GetEnrollmentBlock(DateTimeOffset.UtcNow) == EnrollmentBlock.Full
            );

            var booklets = await db
                .Booklets.Include(b => b.Advisories)
                .Include(b => b.ReviewAssignments)
                .Include(b => b.Submissions)
                    .ThenInclude(s => s.ModuleCheck)
                .AsSplitQuery()
                .ToListAsync();
            Assert.Equal(11, booklets.Count);
            var batch = booklets
                .Where(b => b.Status == BookletStatus.ThirdSubmissionApproved)
                .ToList();
            Assert.Equal(5, batch.Count);
            Assert.All(
                batch,
                b => Assert.True(b.ApprovedThirdSubmission.ModuleCheck!.MeetsRequirement)
            );
            Assert.Contains(
                booklets,
                b =>
                    b.NextSubmission == new SubmissionSlot(3, 2)
                    && b.Submissions.Single(s => s.Number == 3).ModuleCheck!.MeetsRequirement
                        == false
            );
            Assert.Equal(2, booklets.Count(b => b.NextSubmission == new SubmissionSlot(3, 1)));
            var alerts = booklets
                .SelectMany(b => TrackingAlertEvaluator.Evaluate(b, today, 14, 7))
                .ToHashSet();
            Assert.Contains(TrackingAlert.ReviewOverdue, alerts);
            Assert.Contains(TrackingAlert.KeyDateOverdue, alerts);
            Assert.Contains(TrackingAlert.NoAdvisor, alerts);
            Assert.Contains(TrackingAlert.NoReviewer, alerts);
            foreach (var file in await db.Files.ToListAsync())
                Assert.Equal(
                    file.FileSizeBytes,
                    new FileInfo(Path.Combine(root.FullName, file.StoragePath)).Length
                );
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task WithoutFlags_CompletesMissingLeadersAndKeepsData()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var db = lease.Context;
        await AddPreviousGroupAsync(db);
        var active = await db.PersonStatuses.FirstOrDefaultAsync(s => s.Code == "ACTIVE");
        active ??= new PersonStatus { Code = "ACTIVE", Name = "Activo" };
        db.Persons.AddRange(
            new Person
            {
                IdCard = "9000001",
                FirstName = "Sin",
                FirstLastName = "Ficha",
                PersonStatus = active,
            },
            new Person
            {
                IdCard = "9000002",
                FirstName = "Es",
                FirstLastName = "Rover",
                PersonStatus = active,
                FormationCondition = FormationConditionCodes.Rover,
            }
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await RunSeeder(db, AppContext.BaseDirectory, Guid.NewGuid().ToString());
        await RunSeeder(db, AppContext.BaseDirectory, Guid.NewGuid().ToString());

        var people = await db
            .Persons.Include(p => p.ScoutLeader)
            .Where(p => p.User != null)
            .ToListAsync();
        var rover = Assert.Single(people, p => p.ScoutLeader is null);
        Assert.Equal("9000002", rover.IdCard);
        Assert.Equal(FormationConditionCodes.Rover, rover.FormationCondition);
        Assert.All(
            people.Where(p => p != rover),
            p => Assert.Equal(FormationConditionCodes.Leader, p.FormationCondition)
        );
        Assert.True(await db.ScoutGroups.AnyAsync(g => g.Name == PreviousGroup));
        Assert.False(await db.Users.AnyAsync(u => u.Username.StartsWith("demo.")));
    }

    [Fact]
    public async Task Demo_WithoutPassword_KeepsTheDatabase()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var db = lease.Context;
        await AddPreviousGroupAsync(db);

        var (exitCode, _) = await ExecuteAsync(db, AppContext.BaseDirectory, null, "--demo");

        Assert.NotEqual(0, exitCode);
        Assert.True(await db.ScoutGroups.AnyAsync(g => g.Name == PreviousGroup));
    }

    private const string PreviousGroup = "Grupo previo";

    private static async Task AddPreviousGroupAsync(ScoutDbContext db)
    {
        db.ScoutGroups.Add(new ScoutGroup { Name = PreviousGroup, IsActive = true });
        await db.SaveChangesAsync();
    }

    private static async Task RunSeeder(
        ScoutDbContext db,
        string root,
        string password,
        params string[] options
    )
    {
        var (exitCode, output) = await ExecuteAsync(db, root, password, options);
        Assert.True(exitCode == 0, output);
    }

    private static async Task<(int ExitCode, string Output)> ExecuteAsync(
        ScoutDbContext db,
        string root,
        string? password,
        params string[] options
    )
    {
        var info = new ProcessStartInfo("dotnet")
        {
            // En la salida de pruebas las dependencias compartidas las aporta ASP.NET Core.
            ArgumentList =
            {
                "exec",
                "--runtimeconfig",
                Path.ChangeExtension(
                    typeof(DemoSeederTests).Assembly.Location,
                    "runtimeconfig.json"
                ),
                "--depsfile",
                Path.ChangeExtension(typeof(DemoSeederTests).Assembly.Location, "deps.json"),
                typeof(RoleSeeder).Assembly.Location,
            },
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment =
            {
                ["ConnectionStrings__DefaultConnection"] = db.Database.GetConnectionString(),
                ["DSC_SEED_PASSWORD"] = password,
                ["FileStorage__RootPath"] = root,
            },
        };
        foreach (var option in options)
            info.ArgumentList.Add(option);
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdout + await stderr);
    }
}
