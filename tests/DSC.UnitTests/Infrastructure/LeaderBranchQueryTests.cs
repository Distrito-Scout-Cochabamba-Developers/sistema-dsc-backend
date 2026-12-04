using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Infrastructure;
using DSC.Infrastructure.Persistence;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL")]
public class LeaderBranchQueryTests(RequirementsPostgres postgres)
{
    [Fact]
    public async Task WithoutACurrentPrimaryRecordTheCurrentBranchIsEmpty()
    {
        await using var db = await postgres.CreateDatabase(seed: false);
        var leader = await SeedLeaderAsync(db, "9100209");
        await AddRecordAsync(db, leader, "CUBS", "2018-01-01", "2019-12-31", isPrimary: true);
        await AddRecordAsync(db, leader, "SCOUTS", "2020-01-01", null, isPrimary: false);

        Assert.Null(await new LeaderBranchQuery(db).GetCurrentBranchAsync(leader));
    }

    [Fact]
    public async Task AfterMovingFromCubsToRoversTheCurrentBranchIsRoversAndCubsIsPast()
    {
        await using var db = await postgres.CreateDatabase(seed: false);
        var leader = await SeedLeaderAsync(db, "9100209");
        await AddRecordAsync(db, leader, "CUBS", "2015-03-01", "2021-12-31", isPrimary: true);
        await AddRecordAsync(db, leader, "ROVERS", "2022-01-01", null, isPrimary: true);
        var query = new LeaderBranchQuery(db);

        Assert.Equal(new BranchDto("ROVERS", "Rovers"), await query.GetCurrentBranchAsync(leader));
        Assert.Equal([new BranchDto("CUBS", "Lobatos")], await query.GetPastBranchesAsync(leader));
    }

    [Fact]
    public async Task PastBranchesAreTheDistinctBranchesOfTheLeadersOwnClosedRecords()
    {
        await using var db = await postgres.CreateDatabase(seed: false);
        var leader = await SeedLeaderAsync(db, "9100209");
        var otherLeader = await SeedLeaderAsync(db, "9100210");
        await AddRecordAsync(db, leader, "SCOUTS", "2012-01-01", "2013-12-31", isPrimary: true);
        await AddRecordAsync(db, leader, "CUBS", "2014-01-01", "2016-12-31", isPrimary: true);
        await AddRecordAsync(db, leader, "SCOUTS", "2017-01-01", "2018-12-31", isPrimary: false);
        await AddRecordAsync(db, leader, "VENTURERS", "2019-01-01", null, isPrimary: true);
        await AddRecordAsync(
            db,
            otherLeader,
            "ROVERS",
            "2010-01-01",
            "2011-12-31",
            isPrimary: true
        );

        Assert.Equal(
            [new BranchDto("CUBS", "Lobatos"), new BranchDto("SCOUTS", "Exploradores")],
            await new LeaderBranchQuery(db).GetPastBranchesAsync(leader)
        );
    }

    [Fact]
    public async Task ALeaderWithoutHistoryHasNoBranches()
    {
        await using var db = await postgres.CreateDatabase(seed: false);
        var leader = await SeedLeaderAsync(db, "9100209");
        var query = new LeaderBranchQuery(db);

        Assert.Null(await query.GetCurrentBranchAsync(leader));
        Assert.Empty(await query.GetPastBranchesAsync(leader));
    }

    private static async Task<long> SeedLeaderAsync(ScoutDbContext db, string idCard)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO scout_group (name) SELECT 'Grupo de prueba'
                WHERE NOT EXISTS (SELECT 1 FROM scout_group);
            INSERT INTO scout_position (code, name, description)
                SELECT 'UNIT_LEADER', 'Responsable de unidad', 'Incluye manada, tropa, unidad y clan'
                WHERE NOT EXISTS (SELECT 1 FROM scout_position);
            INSERT INTO person (id_card, first_name, first_last_name, person_status_id)
                SELECT {0}, 'Ana', 'Ficticia', id FROM person_status WHERE code = 'ACTIVE';
            """,
            idCard
        );
        return await db.Persons.Where(p => p.IdCard == idCard).Select(p => p.Id).SingleAsync();
    }

    private static async Task AddRecordAsync(
        ScoutDbContext db,
        long personId,
        string branchCode,
        string start,
        string? end,
        bool isPrimary
    )
    {
        db.ScoutAffiliations.Add(
            new ScoutAffiliation
            {
                PersonId = personId,
                ScoutGroupId = await db.ScoutGroups.Select(g => g.Id).FirstAsync(),
                BranchId = await db
                    .Branches.Where(b => b.Code == branchCode)
                    .Select(b => b.Id)
                    .SingleAsync(),
                ScoutPositionId = await db.ScoutPositions.Select(p => p.Id).FirstAsync(),
                ValidFrom = DateOnly.Parse(start),
                ValidUntil = end is null ? null : DateOnly.Parse(end),
                IsPrimary = isPrimary,
            }
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }
}
