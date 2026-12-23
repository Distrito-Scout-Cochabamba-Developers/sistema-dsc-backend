using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 3")]
public class BranchHistoryRepositoryTests(RequirementsPostgres postgres)
{
    [Fact]
    public async Task ConcurrentSecondCurrentPrimary_IsTranslatedToCurrentPrimaryBranchExists()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO scout_group (name) VALUES ('Tunari');
            INSERT INTO scout_position (code, name, description) VALUES ('UNIT_LEADER', 'Responsable de unidad', 'Aclaración');
            INSERT INTO person (id_card, first_name, first_last_name, person_status_id)
                SELECT '9100210', 'Ana', 'Ficticia', id FROM person_status WHERE code = 'ACTIVE';
            """
        );
        var repository = new BranchHistoryRepository(db);
        var personId = await db
            .Persons.Where(p => p.IdCard == "9100210")
            .Select(p => p.Id)
            .SingleAsync();
        var group = await db.ScoutGroups.SingleAsync();
        var position = await db.ScoutPositions.SingleAsync();
        var scouts = (await repository.FindBranchByCodeAsync("SCOUTS", default))!;
        var rovers = (await repository.FindBranchByCodeAsync("ROVERS", default))!;
        var today = new DateOnly(2026, 6, 14);
        var seenHistory = await repository.ListByPersonAsync(personId, default);

        // Otra petición registra su principal vigente entre la lectura y la escritura.
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO scout_affiliation
                (person_id, scout_group_id, branch_id, scout_position_id, valid_from, is_primary)
            VALUES ({0}, {1}, {2}, {3}, DATE '2020-01-01', true)
            """,
            personId,
            group.Id,
            rovers.Id,
            position.Id
        );
        repository.Add(
            ScoutAffiliation.Register(
                personId,
                group.Id,
                scouts.Id,
                position.Id,
                new DateOnly(2021, 1, 1),
                null,
                isPrimary: true,
                today,
                seenHistory
            )
        );

        await Assert.ThrowsAsync<CurrentPrimaryBranchExistsException>(() =>
            repository.SaveChangesAsync(default)
        );
    }
}
