using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using DSC.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DSC.UnitTests.Infrastructure;

[Collection("Training requirements PostgreSQL 3")]
public class GrantedTrainingLevelPostgresTests(RequirementsPostgres postgres)
{
    private const long LeaderId = 1;
    private const long GrantorUserId = 2;
    private const long CertificateId = 3;
    private const short LevelId = 1;
    private static readonly DateOnly Today = new(2026, 12, 5);
    private static readonly DateTime Now = new(2026, 12, 5, 14, 20, 0, DateTimeKind.Utc);

    [Fact]
    public async Task GrantedLevelPersistsOriginGrantorCertificateAndWithdrawal()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        await SeedAsync(db);
        var level = Grant(TrainingLevelOrigin.LevelConfirmation, CertificateId);
        db.ScoutLeaderTrainingLevels.Add(level);
        await db.SaveChangesAsync();
        level.Withdraw("Otorgado por error", GrantorUserId, Now.AddDays(1));
        await db.SaveChangesAsync();

        await using var reader = postgres.Open(db.Database.GetConnectionString()!);
        var saved = await reader.ScoutLeaderTrainingLevels.SingleAsync();
        Assert.Equal(TrainingLevelOrigin.LevelConfirmation, saved.Origin);
        Assert.Equal(new DateOnly(2025, 8, 10), saved.GrantedOn);
        Assert.Equal(GrantorUserId, saved.GrantedByUserId);
        Assert.Equal(Now, saved.GrantedAt);
        Assert.Equal(CertificateId, saved.CertificateFileId);
        Assert.False(saved.IsCurrent);
        Assert.Equal("Otorgado por error", saved.WithdrawalReason);
        Assert.Equal(GrantorUserId, saved.WithdrawnByUserId);
        Assert.Equal(Now.AddDays(1), saved.WithdrawnAt);
    }

    [Fact]
    public async Task ALeaderCannotHoldTheSameLevelCurrentTwice()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        await SeedAsync(db);
        db.ScoutLeaderTrainingLevels.Add(Grant());
        await db.SaveChangesAsync();

        db.ScoutLeaderTrainingLevels.Add(Grant(TrainingLevelOrigin.LevelConfirmation));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(
            "ux_scout_leader_training_level_current",
            Assert.IsType<PostgresException>(ex.InnerException).ConstraintName
        );
    }

    [Fact]
    public async Task AWithdrawnLevelCoexistsWithANewCurrentGrant()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        await SeedAsync(db);
        var withdrawn = Grant();
        withdrawn.Withdraw("Otorgado por error", GrantorUserId, Now);
        db.ScoutLeaderTrainingLevels.Add(withdrawn);
        await db.SaveChangesAsync();

        db.ScoutLeaderTrainingLevels.Add(Grant());
        await db.SaveChangesAsync();

        Assert.Equal(1, await db.ScoutLeaderTrainingLevels.CountAsync(l => l.WithdrawnAt == null));
    }

    [Fact]
    public async Task ACertificateBacksASingleGrant()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        await SeedAsync(db);
        var withdrawn = Grant(certificateFileId: CertificateId);
        withdrawn.Withdraw("Otorgado por error", GrantorUserId, Now);
        db.ScoutLeaderTrainingLevels.Add(withdrawn);
        await db.SaveChangesAsync();

        db.ScoutLeaderTrainingLevels.Add(Grant(certificateFileId: CertificateId));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task RepositoryReportsALevelGrantedMeanwhileAsAlreadyGranted()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        await SeedAsync(db);
        db.ScoutLeaderTrainingLevels.Add(Grant());
        await db.SaveChangesAsync();
        var repository = new LeaderTrainingLevelRepository(db);
        repository.Add(Grant());

        await Assert.ThrowsAsync<TrainingLevelAlreadyGrantedException>(() =>
            repository.SaveChangesAsync(default)
        );
    }

    [Theory]
    [InlineData("NULL", "now()")]
    [InlineData("'   '", "now()")]
    [InlineData("'Motivo'", "NULL")]
    public async Task WithdrawalNeedsReasonWhoAndWhenTogether(string reason, string withdrawnAt)
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        await SeedAsync(db);

        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                $"""
                INSERT INTO scout_leader_training_level
                    (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at,
                     withdrawal_reason, withdrawn_by_user_id, withdrawn_at)
                VALUES ({LeaderId}, {LevelId}, 'MANUAL_REGISTRATION', '2025-08-10', {GrantorUserId}, now(),
                     {reason}, {GrantorUserId}, {withdrawnAt})
                """
            )
        );

        Assert.Equal("ck_scout_leader_training_level_withdrawal", ex.ConstraintName);
    }

    [Fact]
    public async Task UnknownOriginIsRejected()
    {
        await using var dbLease = await postgres.CreateDatabase();
        var db = dbLease.Context;
        await SeedAsync(db);

        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync(
                $"""
                INSERT INTO scout_leader_training_level
                    (person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at)
                VALUES ({LeaderId}, {LevelId}, 'SYSTEM', '2025-08-10', {GrantorUserId}, now())
                """
            )
        );

        Assert.Equal("ck_scout_leader_training_level_origin", ex.ConstraintName);
    }

    [Fact]
    public async Task MigrationCanBeRevertedAndReapplied()
    {
        await using var dbLease = await postgres.CreateDatabase(seed: false);
        var db = dbLease.Context;
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToList();
        var previous = migrations[migrations.IndexOf(AddGrantedTrainingLevel) - 1];

        await migrator.MigrateAsync(previous);
        Assert.Contains(AddGrantedTrainingLevel, await db.Database.GetPendingMigrationsAsync());

        await migrator.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    private static string AddGrantedTrainingLevel =>
        typeof(ScoutDbContext)
            .Assembly.GetTypes()
            .Select(t => t.GetCustomAttributes(typeof(MigrationAttribute), false))
            .SelectMany(a => a.Cast<MigrationAttribute>())
            .Single(a => a.Id.EndsWith("_AddGrantedTrainingLevel"))
            .Id;

    private static ScoutLeaderTrainingLevel Grant(
        TrainingLevelOrigin origin = TrainingLevelOrigin.ManualRegistration,
        long? certificateFileId = null
    ) =>
        ScoutLeaderTrainingLevel.Grant(
            LeaderId,
            LevelId,
            origin,
            new DateOnly(2025, 8, 10),
            GrantorUserId,
            Now,
            certificateFileId,
            null,
            Today,
            []
        );

    private static Task SeedAsync(ScoutDbContext db) =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT p.id, p.ci, p.nombre, p.apellido, s.id FROM person_status s,
                    (VALUES (1, '9100901', 'Ana', 'Rojas'), (2, '9100902', 'Luis', 'Paz'))
                        AS p(id, ci, nombre, apellido)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id) VALUES (1);
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT 2, 2, 'luis', 'luis@example.test', 'hash', id FROM user_status WHERE code = 'ACTIVE';
            INSERT INTO file (id, original_name, storage_path, mime_type, purpose, file_size_bytes, uploaded_by_user_id)
                VALUES (3, 'nivel.pdf', 'files/nivel.pdf', 'application/pdf', 'TRAINING_LEVEL_CERTIFICATE', 1024, 2);
            """
        );
}
