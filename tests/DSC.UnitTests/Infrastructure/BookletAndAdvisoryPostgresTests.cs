using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using DSC.UnitTests.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 2")]
public class BookletAndAdvisoryPostgresTests(RequirementsPostgres postgres)
{
    private const long LeaderId = 101;
    private const long AdvisorA = 102;
    private const long AdvisorB = 103;
    private const short ImI_II = 951;
    private const short ImIII = 952;
    private static readonly DateTime T0 = new(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task BookletAdvisoryAndChangesPersistFullLifecycleWithRejectedBranch()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        await SeedAsync(db);
        var uow = new UnitOfWork(db);
        var booklets = new BookletRepository(db);
        var advisories = new AdvisoryRepository(db);
        var cubsBranchId = await db
            .Branches.Where(b => b.Code == "CUBS")
            .Select(b => b.Id)
            .SingleAsync();

        var (bookletId, firstAdvisoryId) = await uow.ExecuteInTransactionAsync(async ct =>
        {
            var booklet = Booklet.Start(LeaderId, ImI_II, T0);
            var advisory = Advisory.Request(booklet, AdvisorA, T0);
            booklets.Add(booklet);
            await booklets.SaveChangesAsync(ct);
            return (booklet.Id, advisory.Id);
        });

        await uow.ExecuteInTransactionAsync(async ct =>
        {
            var advisory = (await advisories.FindByIdForUpdateAsync(firstAdvisoryId, ct))!;
            advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), T0.AddHours(1));
            advisory.Booklet.ReportIncorrectBranch(cubsBranchId, T0.AddHours(2));
            await advisories.SaveChangesAsync(ct);
            return true;
        });

        await uow.ExecuteInTransactionAsync(async ct =>
        {
            var advisory = (await advisories.FindByIdForUpdateAsync(firstAdvisoryId, ct))!;
            advisory.Terminate(LeaderId, T0.AddDays(2), "Cambio de horario");
            await advisories.SaveChangesAsync(ct);
            return true;
        });

        var secondAdvisoryId = await uow.ExecuteInTransactionAsync(async ct =>
        {
            var booklet = (await booklets.FindByIdForUpdateAsync(bookletId, ct))!;
            booklet.ClearRejectedBranch();
            var replacement = Advisory.Request(booklet, AdvisorB, T0.AddDays(3));
            advisories.Add(replacement);
            await advisories.SaveChangesAsync(ct);
            return replacement.Id;
        });

        await using var reader = postgres.Open(db.Database.GetConnectionString()!);
        var readBooklets = new BookletRepository(reader);
        var readAdvisories = new AdvisoryRepository(reader);

        var loadedBooklet = Assert.Single(await readBooklets.ListByLeaderAsync(LeaderId));
        Assert.Equal(BookletStatus.AwaitingAdvisor, loadedBooklet.Status);
        Assert.Equal("IM I-II", loadedBooklet.TrainingLevel.Code);
        Assert.Null(loadedBooklet.RejectedBranchId);
        Assert.Null(loadedBooklet.BranchRejectedAt);

        var history = await readAdvisories.ListByBookletAsync(bookletId);
        Assert.Equal(2, history.Count);
        Assert.Equal(firstAdvisoryId, history[0].Id);
        Assert.Equal(AdvisoryStatus.Terminated, history[0].Status);
        Assert.Equal(
            [AdvisoryStatus.Requested, AdvisoryStatus.Accepted, AdvisoryStatus.Terminated],
            history[0].Changes.Select(c => c.Status)
        );
        Assert.Equal("Cambio de horario", history[0].Changes.Last().Reason);
        Assert.Equal(LeaderId, history[0].Changes.Last().ChangedByPersonId);

        Assert.Equal(secondAdvisoryId, history[1].Id);
        Assert.Equal(AdvisoryStatus.Requested, history[1].Status);
        Assert.Single(history[1].Changes);

        var byAdvisor = await readAdvisories.ListByAdvisorAsync(AdvisorB);
        Assert.Equal(secondAdvisoryId, Assert.Single(byAdvisor).Id);
    }

    [Fact]
    public async Task CannotPersistTwoActiveBookletsForSameLeaderAndLevel()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        await SeedAsync(db);
        var repo = new BookletRepository(db);

        repo.Add(Booklet.Start(LeaderId, ImI_II, T0));
        await repo.SaveChangesAsync();

        repo.Add(Booklet.Start(LeaderId, ImI_II, T0.AddMinutes(1)));
        await Assert.ThrowsAsync<BookletAlreadyActiveException>(() => repo.SaveChangesAsync());
    }

    [Fact]
    public async Task ClosedBookletAllowsNewActiveBookletAndDistinctLevelsCoexist()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        await SeedAsync(db);
        var repo = new BookletRepository(db);

        var first = Booklet.Start(LeaderId, ImI_II, T0);
        first.MarkNotApproved(LeaderId, T0, "Plazo vencido");
        repo.Add(first);
        await repo.SaveChangesAsync();

        var activeImI_II = Booklet.Start(LeaderId, ImI_II, T0.AddDays(1));
        var activeImIII = Booklet.Start(LeaderId, ImIII, T0.AddDays(2));
        repo.Add(activeImI_II);
        repo.Add(activeImIII);
        await repo.SaveChangesAsync();

        var all = await repo.ListByLeaderAsync(LeaderId);
        Assert.Equal(3, all.Count);
        Assert.Equal(2, all.Count(b => b.IsActive));
    }

    [Fact]
    public async Task PartialUniqueIndexPreventsTwoOpenAdvisoriesForSameBooklet()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        await SeedAsync(db);
        var booklets = new BookletRepository(db);
        var advisories = new AdvisoryRepository(db);

        var booklet = Booklet.Start(LeaderId, ImI_II, T0);
        Advisory.Request(booklet, AdvisorA, T0);
        booklets.Add(booklet);
        await booklets.SaveChangesAsync();

        // Inserta un segundo vínculo REQUESTED directo (simula carrera concurrente en otra sesión).
        await using var secondCtx = postgres.Open(db.Database.GetConnectionString()!);
        var secondAdvisories = new AdvisoryRepository(secondCtx);
        var staleBooklet = await secondCtx.Booklets.Where(b => b.Id == booklet.Id).SingleAsync();
        secondAdvisories.Add(Advisory.Request(staleBooklet, AdvisorB, T0.AddSeconds(1)));

        await Assert.ThrowsAsync<OpenAdvisoryAlreadyExistsException>(() =>
            secondAdvisories.SaveChangesAsync()
        );
    }

    [Fact]
    public async Task LockManyForUpdateLocksBookletsInAscendingIdOrder()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        await SeedAsync(db);
        var uow = new UnitOfWork(db);
        var repo = new BookletRepository(db);

        var b1 = Booklet.Start(LeaderId, ImI_II, T0);
        var b2 = Booklet.Start(LeaderId, ImIII, T0.AddDays(1));
        repo.Add(b1);
        repo.Add(b2);
        await repo.SaveChangesAsync();

        await uow.ExecuteInTransactionAsync(async ct =>
        {
            Assert.True(await CanLockAsync(b1.Id));
            Assert.True(await CanLockAsync(b2.Id));

            await repo.LockManyForUpdateAsync([b2.Id, b1.Id, b2.Id], ct);

            Assert.False(await CanLockAsync(b1.Id));
            Assert.False(await CanLockAsync(b2.Id));
            return true;
        });

        async Task<bool> CanLockAsync(long bookletId)
        {
            await using var other = new NpgsqlConnection(db.Database.GetConnectionString());
            await other.OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT id FROM booklet WHERE id = $1 FOR UPDATE NOWAIT",
                other
            );
            command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = bookletId });
            try
            {
                Assert.Equal(bookletId, await command.ExecuteScalarAsync());
                return true;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.LockNotAvailable)
            {
                return false;
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LockedReadReturnsFreshStateWhenTheContextHadLoadedItBefore(
        bool lockThroughAdvisory
    )
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        await SeedAsync(db);
        var booklet = Booklet.Start(LeaderId, ImI_II, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        db.Booklets.Add(booklet);
        await db.SaveChangesAsync();

        await using var preloaded = postgres.Open(db.Database.GetConnectionString()!);
        await preloaded.Booklets.Include(b => b.Advisories).ThenInclude(a => a.Changes).LoadAsync();
        advisory.TryAccept(AdvisorA, EligibleLevels.Of(AdvisorA), T0.AddHours(1));
        await db.SaveChangesAsync();

        var fresh = await new UnitOfWork(preloaded).ExecuteInTransactionAsync(async ct =>
        {
            if (lockThroughAdvisory)
                return (
                    await new AdvisoryRepository(preloaded).FindByIdForUpdateAsync(advisory.Id, ct)
                )!;
            var locked = await new BookletRepository(preloaded).FindByIdForUpdateAsync(
                booklet.Id,
                ct
            );
            return Assert.Single(locked!.Advisories);
        });

        Assert.Equal(AdvisoryStatus.Accepted, fresh.Status);
        Assert.Equal(BookletStatus.InProgress, fresh.Booklet.Status);
        Assert.Equal(2, fresh.Changes.Count);
    }

    [Fact]
    public async Task PlainReadsAreNotTracked()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        await SeedAsync(db);
        var booklet = Booklet.Start(LeaderId, ImI_II, T0);
        var advisory = Advisory.Request(booklet, AdvisorA, T0);
        db.Booklets.Add(booklet);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        Assert.NotNull(await new BookletRepository(db).FindByIdAsync(booklet.Id));
        Assert.NotNull(await new AdvisoryRepository(db).FindByIdAsync(advisory.Id));

        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task CheckConstraintsRejectInvalidBookletStatusAndHalfRejectedBranch()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        await SeedAsync(db);

        var statusEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO booklet (leader_person_id, training_level_id, status, started_at)
                VALUES (101, 951, 'UNKNOWN', now())
                """
            )
        );
        Assert.Equal("ck_booklet_status", statusEx.ConstraintName);

        var branchEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO booklet (leader_person_id, training_level_id, status, started_at, branch_rejected_at)
                VALUES (101, 951, 'IN_PROGRESS', now(), now())
                """
            )
        );
        Assert.Equal("ck_booklet_rejected_branch", branchEx.ConstraintName);
    }

    [Fact]
    public async Task MigrationCanBeRevertedAndReapplied()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToList();
        var previous = migrations[migrations.IndexOf(AddBookletAndAdvisory) - 1];

        await migrator.MigrateAsync(previous);
        Assert.Contains(AddBookletAndAdvisory, await db.Database.GetPendingMigrationsAsync());

        await migrator.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    private static string AddBookletAndAdvisory =>
        typeof(ScoutDbContext)
            .Assembly.GetTypes()
            .Select(t => t.GetCustomAttributes(typeof(MigrationAttribute), false))
            .SelectMany(a => a.Cast<MigrationAttribute>())
            .Single(a => a.Id.EndsWith("_AddBookletAndAdvisory"))
            .Id;

    private static Task SeedAsync(ScoutDbContext db) =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO training_line (code, name) VALUES ('PJ', 'Programa de Jóvenes')
                ON CONFLICT (code) DO NOTHING;
            INSERT INTO training_level (id, code, name, training_line_id)
                SELECT l.id, l.code, l.name, line.id FROM training_line line,
                    (VALUES (951, 'IM I-II', 'Insignia de Madera I-II', 'PJ'),
                            (952, 'IM III', 'Insignia de Madera III', 'PJ')) AS l(id, code, name, line_code)
                WHERE line.code = l.line_code;
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT p.id, p.ci, p.nombre, p.apellido, s.id FROM person_status s,
                    (VALUES (101, '9100101', 'Ana', 'Rojas'),
                            (102, '9100102', 'Diego', 'Flores'),
                            (103, '9100103', 'Carla', 'Mendez')) AS p(id, ci, nombre, apellido)
                WHERE s.code = 'ACTIVE';
            """
        );
}
