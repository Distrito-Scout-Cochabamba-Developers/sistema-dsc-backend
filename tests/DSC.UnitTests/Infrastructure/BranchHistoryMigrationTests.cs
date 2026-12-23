using DSC.Domain.Entities;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 5")]
public class BranchHistoryMigrationTests(RequirementsPostgres postgres)
{
    [Fact]
    public async Task FreshInstallHasTheFourBranchesWithStableCodes()
    {
        await using var dbLease = await postgres.CreateDatabase(migrate: false, seed: false);
        var db = dbLease.Context;
        await db.Database.MigrateAsync();

        var branches = await db
            .Branches.OrderBy(b => b.Id)
            .Select(b => new { b.Code, b.Name })
            .ToListAsync();

        Assert.Equal(
            [
                new { Code = "CUBS", Name = "Lobatos" },
                new { Code = "SCOUTS", Name = "Exploradores" },
                new { Code = "VENTURERS", Name = "Pioneros" },
                new { Code = "ROVERS", Name = "Rovers" },
            ],
            branches
        );
    }

    [Fact]
    public async Task APersonCannotHaveTwoCurrentPrimaryRecords()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        var personId = await SeedHistoryCatalogsAsync(db);
        await InsertRecordAsync(db, personId, "2020-01-01", null, isPrimary: true);

        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRecordAsync(db, personId, "2024-01-01", null, isPrimary: true)
        );

        Assert.Equal("ux_scout_affiliation_person_current_primary", ex.ConstraintName);
    }

    [Fact]
    public async Task ClosedAndNonPrimaryRecordsCoexistWithTheCurrentPrimary()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        var personId = await SeedHistoryCatalogsAsync(db);
        await InsertRecordAsync(db, personId, "2018-01-01", "2019-12-31", isPrimary: true);
        await InsertRecordAsync(db, personId, "2020-01-01", null, isPrimary: true);
        await InsertRecordAsync(db, personId, "2021-01-01", null, isPrimary: false);

        Assert.Equal(3, await db.ScoutAffiliations.CountAsync(a => a.PersonId == personId));
    }

    [Fact]
    public async Task EndDateBeforeStartDateIsRejected()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        var personId = await SeedHistoryCatalogsAsync(db);

        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertRecordAsync(db, personId, "2020-01-01", "2019-12-31", isPrimary: false)
        );

        Assert.Equal("ck_scout_affiliation_valid_range", ex.ConstraintName);
    }

    [Fact]
    public async Task APositionRequiresADescription()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;

        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                "INSERT INTO scout_position (code, name) VALUES ('UNIT_LEADER', 'Responsable de unidad')"
            )
        );

        Assert.Equal(PostgresErrorCodes.NotNullViolation, ex.SqlState);
    }

    private static async Task<long> SeedHistoryCatalogsAsync(DbContext db)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO scout_group (name) VALUES ('Grupo de prueba');
            INSERT INTO scout_position (code, name, description) VALUES ('TEST', 'Cargo de prueba', 'Aclaración');
            INSERT INTO person (id_card, first_name, first_last_name, person_status_id)
                SELECT '9100207', 'Ana', 'Ficticia', id FROM person_status WHERE code = 'ACTIVE';
            """
        );
        return await db
            .Database.SqlQueryRaw<long>(
                "SELECT id AS \"Value\" FROM person WHERE id_card = '9100207'"
            )
            .SingleAsync();
    }

    private static Task InsertRecordAsync(
        DbContext db,
        long personId,
        string start,
        string? end,
        bool isPrimary
    ) =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO scout_affiliation
                (person_id, scout_group_id, branch_id, scout_position_id, valid_from, valid_until, is_primary)
            SELECT {0}, (SELECT id FROM scout_group LIMIT 1), (SELECT id FROM branch WHERE code = 'CUBS'),
                (SELECT id FROM scout_position LIMIT 1), {1}::date, NULLIF({2}, '')::date, {3}
            """,
            personId,
            start,
            end ?? "",
            isPrimary
        );
}
