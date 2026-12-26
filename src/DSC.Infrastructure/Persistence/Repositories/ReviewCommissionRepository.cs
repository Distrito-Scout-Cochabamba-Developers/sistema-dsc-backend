using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence.Repositories;

public class ReviewCommissionRepository(ScoutDbContext dbContext) : IReviewCommissionRepository
{
    // Espacio de nombres reservado de pg_advisory_xact_lock(int, int), como PersonCiLock. No reutilizar.
    private const int LockNamespace = 261_001;

    public Task LockAsync(CancellationToken cancellationToken)
    {
        EnsureTransaction();
        return dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({LockNamespace}, 0)",
            cancellationToken
        );
    }

    public async Task<ReviewCommissionMembership?> FindForUpdateAsync(
        long id,
        CancellationToken cancellationToken
    ) =>
        (
            await LoadLockedAsync(
                $"SELECT id AS \"Value\" FROM review_commission_membership WHERE id = {id} FOR UPDATE",
                cancellationToken
            )
        ).SingleOrDefault();

    public Task<IReadOnlyList<ReviewCommissionMembership>> ListByPersonForUpdateAsync(
        long personId,
        CancellationToken cancellationToken
    ) =>
        LoadLockedAsync(
            $"SELECT id AS \"Value\" FROM review_commission_membership WHERE person_id = {personId} ORDER BY id FOR UPDATE",
            cancellationToken
        );

    public Task<IReadOnlyList<ReviewCommissionMembership>> ListOverdueForUpdateAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken
    ) =>
        LoadLockedAsync(
            $"SELECT id AS \"Value\" FROM review_commission_membership WHERE status = {ReviewCommissionMembershipStatus.Pending} AND expires_at <= {nowUtc} ORDER BY id FOR UPDATE",
            cancellationToken
        );

    public async Task AddAsync(
        ReviewCommissionMembership membership,
        CancellationToken cancellationToken
    )
    {
        // Primero se guarda el vencimiento de la invitación anterior: libera el índice único antes del alta.
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ReviewCommissionMemberships.Add(membership);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: ReviewCommissionMembershipConfiguration.OpenIndex
                    }
            )
        {
            dbContext.ChangeTracker.Clear();
            throw new AlreadyInReviewCommissionException();
        }
    }

    public Task SaveAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public Task<ReviewCommissionMembership?> FindByIdAsync(
        long id,
        CancellationToken cancellationToken
    ) => WithPeople().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ReviewCommissionMembership>> ListAsync(
        CancellationToken cancellationToken
    ) => await WithPeople().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ReviewCommissionMembership>> ListAnswerableByPersonAsync(
        long personId,
        DateTime nowUtc,
        CancellationToken cancellationToken
    ) =>
        await WithPeople()
            .Where(x =>
                x.PersonId == personId
                && x.Status == ReviewCommissionMembershipStatus.Pending
                && x.ExpiresAt > nowUtc
            )
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<long>> ListMemberPersonIdsAsync(
        CancellationToken cancellationToken
    ) => await Members().Select(x => x.PersonId).Order().ToListAsync(cancellationToken);

    public Task<bool> IsMemberAsync(long personId, CancellationToken cancellationToken) =>
        Members().AnyAsync(x => x.PersonId == personId, cancellationToken);

    private IQueryable<ReviewCommissionMembership> Members() =>
        dbContext.ReviewCommissionMemberships.Where(x =>
            x.Status == ReviewCommissionMembershipStatus.Accepted
        );

    private IQueryable<ReviewCommissionMembership> WithPeople() =>
        dbContext
            .ReviewCommissionMemberships.AsNoTracking()
            .Include(x => x.ScoutLeader.Person)
            .Include(x => x.Changes.OrderBy(change => change.Id))
                .ThenInclude(x => x.ChangedByUser!.Person)
            .OrderByDescending(x => x.InvitedAt)
            .ThenByDescending(x => x.Id)
            .AsSplitQuery();

    private async Task<IReadOnlyList<ReviewCommissionMembership>> LoadLockedAsync(
        FormattableString lockingQuery,
        CancellationToken cancellationToken
    )
    {
        EnsureTransaction();
        var ids = await dbContext
            .Database.SqlQuery<long>(lockingQuery)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
            return [];
        return await dbContext
            .ReviewCommissionMemberships.Where(x => ids.Contains(x.Id))
            .Include(x => x.ScoutLeader.Person)
            .Include(x => x.Changes.OrderBy(change => change.Id))
                .ThenInclude(x => x.ChangedByUser!.Person)
            .OrderBy(x => x.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
    }

    private void EnsureTransaction()
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException(
                "Bloquear la Comisión Revisora requiere una transacción."
            );
    }
}
