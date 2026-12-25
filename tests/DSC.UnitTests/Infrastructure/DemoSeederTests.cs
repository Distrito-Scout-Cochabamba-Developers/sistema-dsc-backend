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
    public async Task Demo_CommitsPlayableScenariosAndPreservesProgressOnRerun()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var db = lease.Context;
        var root = Directory.CreateTempSubdirectory("dsc-demo-");
        try
        {
            var password = Guid.NewGuid().ToString();
            await TrainingCatalogSeeder.SeedAsync(db);
            var originalVersion = await db
                .TrainingLevelRequirements.Where(r => r.TrainingLevel.Code == "IM I-II")
                .Select(r => r.Version)
                .SingleAsync();
            db.ChangeTracker.Clear();
            await RunSeeder(db, root.FullName, "--demo", password);
            Assert.True(
                await db.TrainingLevelRequirements.AnyAsync(r => r.Version == originalVersion)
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

            open.IsRegistrationOpen = false;
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            await RunSeeder(db, root.FullName, "--demo", Guid.NewGuid().ToString());
            Assert.False(
                (
                    await db.TrainingModuleSessions.SingleAsync(s => s.Id == open.Id)
                ).IsRegistrationOpen
            );
            Assert.Equal(
                admin.Password,
                (await db.Users.SingleAsync(u => u.Id == admin.Id)).Password
            );
            Assert.Equal(11, await db.Booklets.CountAsync());
            Assert.Equal(2, await db.TrainingModuleSessions.CountAsync(s => s.Capacity == 2));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    internal static async Task RunSeeder(
        ScoutDbContext db,
        string root,
        string option,
        string? password = null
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
                option,
            },
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment =
            {
                ["ConnectionStrings__DefaultConnection"] = db.Database.GetConnectionString(),
                ["DSC_SEED_PASSWORD"] = password,
                ["FileStorage__RootPath"] = root,
            },
        };
        using var process = Process.Start(info)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, await stdout + await stderr);
    }
}
