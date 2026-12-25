using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 6")]
public class SimplifyFacilityMigrationTests(RequirementsPostgres postgres)
{
    private const string Previous = "20261224141917_CancelIneligibleAcceptances";

    [Fact]
    public async Task KeepsPlacesTheirSessionsAndTheRuleForNames()
    {
        await using var lease = await postgres.CreateDatabase(migrate: false, seed: false);
        var db = lease.Context;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Previous);
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO facility_type (id, code, name) VALUES (1, 'SEDE', 'Sede distrital');
            INSERT INTO facility (id, facility_type_id, code, name, capacity, parent_facility_id)
            VALUES (1, 1, 'A', 'Salón  Peña', 25, NULL), (2, 1, 'B', 'salon pena', NULL, 1);
            """
        );

        await migrator.MigrateAsync();

        var places = await db.Facilities.AsNoTracking().OrderBy(item => item.Id).ToListAsync();
        Assert.Equal(new short?[] { 25, null }, places.Select(place => place.Capacity));
        Assert.Equal("salon pena (2)", places[1].Name);
        var stored = await db
            .Database.SqlQueryRaw<string>(
                "SELECT normalized_name AS \"Value\" FROM facility ORDER BY id"
            )
            .ToListAsync();
        Assert.Equal(places.Select(place => place.NormalizedName), stored);

        await migrator.MigrateAsync(Previous);
        await migrator.MigrateAsync();
        Assert.Equal(2, await db.Facilities.CountAsync());
    }
}
