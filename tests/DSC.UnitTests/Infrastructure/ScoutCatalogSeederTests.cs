using DSC.Seeder;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL")]
public class ScoutCatalogSeederTests(RequirementsPostgres postgres)
{
    private static readonly string[] DistrictScoutGroups =
    [
        "La Salle",
        "Loyola",
        "Impessa",
        "Aleman",
        "Panda",
        "Mafeking",
        "España",
        "Anglo Americano",
        "Ceibo",
        "Fortaleza",
        "Tunari",
        "Brownsea",
        "Semilla",
        "San Andrews",
        "Intidrac",
        "Primavera",
        "Kairos",
    ];

    private static ScoutCatalogManifest DevManifest() =>
        ScoutCatalogManifest.Load(Path.Combine(AppContext.BaseDirectory, "scout-catalogs.json"));

    [Fact]
    public void DevManifest_ListsTheDistrictScoutGroupsAndTheUnitPositions()
    {
        var manifest = DevManifest();

        Assert.Equal(DistrictScoutGroups.Order(), manifest.ScoutGroups.Select(g => g.Name).Order());
        Assert.Equal(
            [
                ("UNIT_LEADER", "Responsable de unidad", "Incluye manada, tropa, unidad y clan"),
                ("UNIT_ASSISTANT", "Asistente de unidad", "Incluye manada, tropa, unidad y clan"),
            ],
            manifest.ScoutPositions.Select(p => (p.Code, p.Name, p.Description))
        );
    }

    [Fact]
    public void Load_RejectsAPositionWithoutDescription()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(
            path,
            """{ "scoutGroups": [], "scoutPositions": [{ "code": "UNIT_LEADER", "name": "Responsable de unidad" }] }"""
        );

        Assert.Throws<InvalidOperationException>(() => ScoutCatalogManifest.Load(path));
    }

    [Fact]
    public async Task Seed_CreatesActiveScoutGroupsAndPositionsFromTheManifest()
    {
        await using var db = await postgres.CreateDatabase(seed: false);

        await ScoutCatalogSeeder.SeedAsync(db, DevManifest());

        db.ChangeTracker.Clear();
        Assert.Equal(
            DistrictScoutGroups.Order(),
            (await db.ScoutGroups.Where(g => g.IsActive).Select(g => g.Name).ToListAsync()).Order()
        );
        Assert.Equal(
            ["UNIT_ASSISTANT", "UNIT_LEADER"],
            await db.ScoutPositions.OrderBy(p => p.Code).Select(p => p.Code).ToListAsync()
        );
    }

    [Fact]
    public async Task Seed_IsIdempotentAndKeepsExistingRows()
    {
        await using var db = await postgres.CreateDatabase(seed: false);
        var manifest = new ScoutCatalogManifest
        {
            ScoutGroups = [new() { Name = "La Salle" }, new() { Name = "Tunari" }],
            ScoutPositions =
            [
                new()
                {
                    Code = "UNIT_LEADER",
                    Name = "Responsable de unidad",
                    Description = "Incluye manada, tropa, unidad y clan",
                },
            ],
        };
        db.ScoutGroups.Add(new() { Name = "La Salle", IsActive = false });
        await db.SaveChangesAsync();

        await ScoutCatalogSeeder.SeedAsync(db, manifest);
        await ScoutCatalogSeeder.SeedAsync(db, manifest);

        db.ChangeTracker.Clear();
        Assert.Equal(2, await db.ScoutGroups.CountAsync());
        Assert.False((await db.ScoutGroups.SingleAsync(g => g.Name == "La Salle")).IsActive);
        Assert.Equal(
            "Responsable de unidad",
            (await db.ScoutPositions.SingleAsync(p => p.Code == "UNIT_LEADER")).Name
        );
    }
}
