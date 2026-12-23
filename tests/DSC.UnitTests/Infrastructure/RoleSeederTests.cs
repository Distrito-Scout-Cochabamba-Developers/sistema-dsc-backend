using System.Text.Json;
using DSC.Application.Authorization;
using DSC.Domain.Entities;
using DSC.Infrastructure.Persistence;
using DSC.Seeder;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 4")]
public class RoleSeederTests(RequirementsPostgres postgres)
{
    private const string Code = "DISTRICT_TRAINING_MANAGER";

    [Fact]
    public async Task EnsureRoles_CreatesDistrictTrainingManagerWithItsDisplayName()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;

        var created = await RoleSeeder.EnsureRolesAsync(db, [Code]);

        var role = await db.Roles.SingleAsync(r => r.Code == Code);
        Assert.Equal("Responsable de Formación Distrital", role.Name);
        Assert.True(role.IsActive);
        Assert.Contains(Code, created.Keys);
    }

    [Fact]
    public async Task EnsureRoles_CreatesEveryCatalogRoleWithItsDisplayNameEvenIfNoManifestUserHasIt()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;

        var created = await RoleSeeder.EnsureRolesAsync(db, []);

        foreach (var expected in SystemRoles.All)
        {
            var role = await db.Roles.SingleAsync(r => r.Code == expected.Code);
            Assert.Equal(expected.DisplayName, role.Name);
            Assert.True(role.IsActive, expected.Code);
            Assert.Contains(expected.Code, created.Keys);
        }
    }

    [Fact]
    public async Task EnsureRoles_GivesTheSecretariatItsGlossaryName()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;

        await RoleSeeder.EnsureRolesAsync(db, []);

        Assert.Equal(
            "Secretaría Distrital",
            (await db.Roles.SingleAsync(r => r.Code == "DISTRICT_SECRETARY")).Name
        );
    }

    [Fact]
    public async Task EnsureRoles_RenamesAnExistingCatalogRoleToItsDisplayNameWithoutReturningIt()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        db.Roles.Add(
            new Role
            {
                Code = Code,
                Name = "Nombre previo",
                IsActive = false,
            }
        );
        await db.SaveChangesAsync();

        var created = await RoleSeeder.EnsureRolesAsync(db, []);

        // Devuelve solo los roles creados en esta llamada; el renombrado no cuenta como creado.
        Assert.DoesNotContain(Code, created.Keys);
        db.ChangeTracker.Clear();
        var existing = await db.Roles.SingleAsync(r => r.Code == Code);
        Assert.Equal("Responsable de Formación Distrital", existing.Name);
        Assert.False(existing.IsActive);
        Assert.Equal(1, await db.Roles.CountAsync(r => r.Code == Code));
    }

    [Fact]
    public async Task EnsureRoles_SecondRunCreatesAndChangesNothing()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        db.Roles.Add(new Role { Code = Code, Name = "Nombre previo" });
        await db.SaveChangesAsync();

        await RoleSeeder.EnsureRolesAsync(db, [Code, "QUARTERMASTER"]);
        db.ChangeTracker.Clear();
        var afterFirst = await RolesSnapshot(db);

        var second = await RoleSeeder.EnsureRolesAsync(db, [Code, "QUARTERMASTER"]);

        Assert.Empty(second);
        Assert.False(db.ChangeTracker.HasChanges());
        db.ChangeTracker.Clear();
        Assert.Equal(afterFirst, await RolesSnapshot(db));
    }

    [Fact]
    public async Task EnsureRoles_KeepsTheNameOfAnExistingRoleOutsideTheCatalog()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        db.Roles.Add(new Role { Code = "OUTSIDE_CATALOG_ROLE", Name = "Rol externo" });
        await db.SaveChangesAsync();

        var created = await RoleSeeder.EnsureRolesAsync(db, ["OUTSIDE_CATALOG_ROLE"]);

        Assert.DoesNotContain("OUTSIDE_CATALOG_ROLE", created.Keys);
        db.ChangeTracker.Clear();
        Assert.Equal(
            "Rol externo",
            (await db.Roles.SingleAsync(r => r.Code == "OUTSIDE_CATALOG_ROLE")).Name
        );
    }

    [Fact]
    public async Task EnsureRoles_UsesTheCodeAsNameForRolesWithoutDisplayName()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;

        await RoleSeeder.EnsureRolesAsync(db, ["OUTSIDE_CATALOG_ROLE"]);

        Assert.Equal(
            "OUTSIDE_CATALOG_ROLE",
            (await db.Roles.SingleAsync(r => r.Code == "OUTSIDE_CATALOG_ROLE")).Name
        );
    }

    [Fact]
    public async Task SeededRole_CanBeAssignedToAUserAndShowsUpAsActiveRole()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        var roles = await RoleSeeder.EnsureRolesAsync(db, [Code]);
        var today = new DateOnly(2026, 12, 3);
        db.Users.Add(
            new User
            {
                Username = "responsable.formacion",
                Email = "responsable.formacion@example.test",
                Password = "hash",
                UserStatus = await db.UserStatuses.SingleAsync(s => s.Code == "ACTIVE"),
                Person = new Person
                {
                    IdCard = "9000012",
                    FirstName = "Responsable",
                    FirstLastName = "Prueba",
                    PersonStatus = await db.PersonStatuses.SingleAsync(s => s.Code == "ACTIVE"),
                },
                UserRoles = [new UserRole { Role = roles[Code], ValidFrom = today }],
            }
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var user = await db
            .Users.Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            .SingleAsync(u => u.Username == "responsable.formacion");

        Assert.Equal([Code], user.GetActiveRoleCodes(today));
    }

    private static async Task<string[]> RolesSnapshot(ScoutDbContext db) =>
        (await db.Roles.OrderBy(r => r.Code).ToListAsync())
            .Select(r => $"{r.Code}|{r.Name}|{r.IsActive}")
            .ToArray();

    [Fact]
    public void DevUsersManifest_HasADistrictTrainingManagerUser()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "dev-users.json");
        using var manifest = JsonDocument.Parse(File.ReadAllText(path));

        var holders = manifest
            .RootElement.GetProperty("users")
            .EnumerateArray()
            .Where(user =>
                user.GetProperty("roles").EnumerateArray().Any(role => role.GetString() == Code)
            )
            .ToArray();

        var holder = Assert.Single(holders);
        Assert.Equal("responsable.formacion", holder.GetProperty("username").GetString());
        Assert.Equal("LEADER", holder.GetProperty("formationCondition").GetString());
    }
}
