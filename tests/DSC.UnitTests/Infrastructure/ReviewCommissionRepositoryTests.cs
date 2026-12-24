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

[Collection("Training requirements PostgreSQL 5")]
public class ReviewCommissionRepositoryTests(RequirementsPostgres postgres)
{
    private const long Ana = 1;
    private const long Luis = 2;
    private const long AnaUser = 11;
    private const long ManagerUser = 13;
    private static readonly DateTime Now = new(2027, 1, 10, 14, 0, 0, DateTimeKind.Utc);
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task HistoryKeepsEveryTransitionWithWhoWhenAndReason()
    {
        await using var lease = await CreateAsync();
        var id = await InviteAsync(lease, Ana, Now);
        await ChangeAsync(
            lease,
            id,
            m => m.TryAccept(Ana, AnaUser, EligibleLevels.Of(Ana), Now.AddDays(1))
        );
        await ChangeAsync(lease, id, m => m.Remove(ManagerUser, "Viaje", Now.AddDays(2)));

        await using var reader = Open(lease);
        var saved = Assert.Single(await new ReviewCommissionRepository(reader).ListAsync(None));

        Assert.Equal("Ana", saved.ScoutLeader.Person.FirstName);
        Assert.Equal(ReviewCommissionMembershipStatus.Removed, saved.Status);
        Assert.Equal(Now, saved.InvitedAt);
        Assert.Equal(Now.AddDays(7), saved.ExpiresAt);
        Assert.Equal(
            [
                ("PENDING", "Marta", Now, null),
                ("ACCEPTED", "Ana", Now.AddDays(1), null),
                ("REMOVED", "Marta", Now.AddDays(2), "Viaje"),
            ],
            saved.Changes.Select(c =>
                (c.Status, c.ChangedByUser!.Person.FirstName, c.ChangedAt, c.Reason)
            )
        );
    }

    [Fact]
    public async Task ARemovedMemberCanBeInvitedAgain()
    {
        await using var lease = await CreateAsync();
        var first = await InviteAsync(lease, Ana, Now);
        await ChangeAsync(
            lease,
            first,
            m => m.TryAccept(Ana, AnaUser, EligibleLevels.Of(Ana), Now)
        );
        await ChangeAsync(lease, first, m => m.Remove(ManagerUser, null, Now));

        var second = await InviteAsync(lease, Ana, Now.AddDays(1));

        await using var reader = Open(lease);
        var all = await new ReviewCommissionRepository(reader).ListAsync(None);
        Assert.Equal([second, first], all.Select(m => m.Id));
    }

    [Fact]
    public async Task InvitingAgainClosesTheOverdueInvitationInTheSameOperation()
    {
        await using var lease = await CreateAsync();
        await InviteAsync(lease, Ana, Now);

        await InviteAsync(lease, Ana, Now.AddDays(7));

        await using var reader = Open(lease);
        var all = await new ReviewCommissionRepository(reader).ListAsync(None);
        Assert.Equal(["PENDING", "EXPIRED"], all.Select(m => m.Status));
        Assert.Null(all[1].Changes.Last().ChangedByUser);
    }

    [Fact]
    public async Task SimultaneousInvitationsLeaveOnlyOneOpen()
    {
        await using var lease = await CreateAsync();

        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => AttemptAsync(() => InviteAsync(lease, Ana, Now)))
        );

        Assert.Single(results, ex => ex is null);
        Assert.All(
            results.Where(ex => ex is not null),
            ex => Assert.IsType<AlreadyInReviewCommissionException>(ex)
        );
        await using var reader = Open(lease);
        Assert.Equal(1, await reader.ReviewCommissionMemberships.CountAsync());
    }

    [Fact]
    public async Task SimultaneousAnswersKeepOnlyTheFirst()
    {
        await using var lease = await CreateAsync();
        var id = await InviteAsync(lease, Ana, Now);

        var results = await Task.WhenAll(
            AttemptAsync(() =>
                ChangeAsync(lease, id, m => m.TryAccept(Ana, AnaUser, EligibleLevels.Of(Ana), Now))
            ),
            AttemptAsync(() => ChangeAsync(lease, id, m => m.Reject(Ana, AnaUser, Now)))
        );

        Assert.Single(results, ex => ex is null);
        Assert.Single(results, ex => ex is ReviewCommissionInvitationAlreadyAnsweredException);
        await using var reader = Open(lease);
        var saved = Assert.Single(await new ReviewCommissionRepository(reader).ListAsync(None));
        Assert.Equal(2, saved.Changes.Count);
        Assert.Equal(saved.Status, saved.Changes.Last().Status);
    }

    [Fact]
    public async Task OnlyAcceptedInvitationsAreMembers()
    {
        await using var lease = await CreateAsync();
        var ana = await InviteAsync(lease, Ana, Now);
        await InviteAsync(lease, Luis, Now);
        await ChangeAsync(lease, ana, m => m.TryAccept(Ana, AnaUser, EligibleLevels.Of(Ana), Now));

        await using var reader = Open(lease);
        Assert.Equal(
            [Ana],
            await new ReviewCommissionRepository(reader).ListMemberPersonIdsAsync(None)
        );
    }

    [Fact]
    public async Task AnInvitationIsAnswerableUntilItExpiresAndOverdueFromThenOn()
    {
        await using var lease = await CreateAsync();
        var ana = await InviteAsync(lease, Ana, Now);
        await InviteAsync(lease, Luis, Now.AddDays(1));
        var expiresAt = Now.AddDays(7);

        await using var reader = Open(lease);
        var repository = new ReviewCommissionRepository(reader);
        Assert.Equal(
            [ana],
            (
                await repository.ListAnswerableByPersonAsync(Ana, expiresAt.AddSeconds(-1), None)
            ).Select(m => m.Id)
        );
        Assert.Empty(await repository.ListAnswerableByPersonAsync(Ana, expiresAt, None));

        await using var transaction = await reader.Database.BeginTransactionAsync();
        Assert.Empty(await repository.ListOverdueForUpdateAsync(expiresAt.AddSeconds(-1), None));
        Assert.Equal(
            [ana],
            (await repository.ListOverdueForUpdateAsync(expiresAt, None)).Select(m => m.Id)
        );
    }

    [Fact]
    public async Task TheCommissionLockIsHeldUntilTheTransactionEnds()
    {
        await using var lease = await CreateAsync();
        await using var first = Open(lease);
        await using var second = Open(lease);
        await using var firstTransaction = await first.Database.BeginTransactionAsync();
        await using var secondTransaction = await second.Database.BeginTransactionAsync();
        await new ReviewCommissionRepository(first).LockAsync(None);
        await second.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '300ms'");

        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            new ReviewCommissionRepository(second).LockAsync(None)
        );
        Assert.Equal(PostgresErrorCodes.LockNotAvailable, ex.SqlState);

        await firstTransaction.CommitAsync();
        await secondTransaction.RollbackAsync();
        await using var retry = await second.Database.BeginTransactionAsync();
        await new ReviewCommissionRepository(second).LockAsync(None);
    }

    [Fact]
    public async Task LockingRequiresATransaction()
    {
        await using var lease = await CreateAsync();
        var repository = new ReviewCommissionRepository(lease.Context);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.LockAsync(None));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.FindForUpdateAsync(1, None)
        );
    }

    [Theory]
    [InlineData("'UNKNOWN'", "11", "ck_review_commission_membership_change_status")]
    [InlineData("'ACCEPTED'", "NULL", "ck_review_commission_membership_change_user")]
    [InlineData("'EXPIRED'", "11", "ck_review_commission_membership_change_user")]
    public async Task TheDatabaseRejectsInconsistentChanges(
        string status,
        string userId,
        string constraint
    )
    {
        await using var lease = await CreateAsync();
        var id = await InviteAsync(lease, Ana, Now);

        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            lease.Context.Database.ExecuteSqlRawAsync(
                $"INSERT INTO review_commission_membership_change (membership_id, status, changed_by_user_id, changed_at) VALUES ({id}, {status}, {userId}, now())"
            )
        );

        Assert.Equal(constraint, ex.ConstraintName);
    }

    [Fact]
    public async Task MigrationCanBeRevertedAndReapplied()
    {
        await using var lease = await postgres.CreateDatabase(seed: false);
        var db = lease.Context;
        var migrations = db.Database.GetMigrations().ToList();
        var index = migrations.FindIndex(id => id.EndsWith("_AddReviewCommissionMembership"));
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(migrations[index - 1]);
        Assert.Contains(migrations[index], await db.Database.GetPendingMigrationsAsync());

        await migrator.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private async Task<RequirementsPostgres.DatabaseLease> CreateAsync()
    {
        var lease = await postgres.CreateDatabase();
        await lease.Context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO person (id, id_card, first_name, first_last_name, person_status_id)
                SELECT p.id, p.ci, p.nombre, p.apellido, s.id FROM person_status s,
                    (VALUES (1, '9100901', 'Ana', 'Rojas'), (2, '9100902', 'Luis', 'Paz'),
                        (3, '9100903', 'Marta', 'Soria')) AS p(id, ci, nombre, apellido)
                WHERE s.code = 'ACTIVE';
            INSERT INTO scout_leader (person_id) VALUES (1), (2);
            INSERT INTO "user" (id, person_id, username, email, password, user_status_id)
                SELECT u.id, u.person_id, u.username, u.username || '@example.test', 'hash', s.id
                FROM user_status s, (VALUES (11, 1, 'ana'), (13, 3, 'marta')) AS u(id, person_id, username)
                WHERE s.code = 'ACTIVE';
            """
        );
        return lease;
    }

    private ScoutDbContext Open(RequirementsPostgres.DatabaseLease lease) =>
        postgres.Open(lease.Context.Database.GetConnectionString()!);

    private async Task<long> InviteAsync(
        RequirementsPostgres.DatabaseLease lease,
        long personId,
        DateTime now
    )
    {
        await using var db = Open(lease);
        var repository = new ReviewCommissionRepository(db);
        return await new UnitOfWork(db).ExecuteInTransactionAsync(async ct =>
        {
            var membership = ReviewCommissionMembership.Invite(
                personId,
                [Granted(personId, "ASESOR_PERSONAL_FORMACION"), Granted(personId, "IM III")],
                await repository.ListByPersonForUpdateAsync(personId, ct),
                ManagerUser,
                now,
                TimeSpan.FromDays(7)
            );
            await repository.AddAsync(membership, ct);
            return membership.Id;
        });
    }

    private async Task<long> ChangeAsync(
        RequirementsPostgres.DatabaseLease lease,
        long id,
        Action<ReviewCommissionMembership> change
    )
    {
        await using var db = Open(lease);
        var repository = new ReviewCommissionRepository(db);
        return await new UnitOfWork(db).ExecuteInTransactionAsync(async ct =>
        {
            change((await repository.FindForUpdateAsync(id, ct))!);
            await repository.SaveAsync(ct);
            return id;
        });
    }

    private static async Task<Exception?> AttemptAsync(Func<Task<long>> operation)
    {
        try
        {
            await operation();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private static ScoutLeaderTrainingLevel Granted(long personId, string code)
    {
        var level = ScoutLeaderTrainingLevel.Grant(
            personId,
            1,
            TrainingLevelOrigin.ManualRegistration,
            new DateOnly(2025, 1, 1),
            ManagerUser,
            Now,
            null,
            null,
            new DateOnly(2027, 1, 10),
            []
        );
        level.TrainingLevel = new TrainingLevel(1, code, code, 1);
        return level;
    }
}
