using DSC.Domain.Entities;
using DSC.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence.Repositories;

public class FacilityRepository(ScoutDbContext dbContext) : IFacilityRepository
{
    public async Task<IReadOnlyList<FacilityUsage>> ListAsync(
        bool includeInactive,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .Facilities.AsNoTracking()
            .Where(facility => includeInactive || facility.IsActive)
            .OrderBy(facility => facility.Name)
            .ThenBy(facility => facility.Id)
            .Select(facility => new FacilityUsage(
                facility,
                facility.Schedules.Any() || facility.ScoutGroups.Any()
            ))
            .ToListAsync(cancellationToken);

    public Task<Facility?> GetTrackedByIdAsync(
        long id,
        CancellationToken cancellationToken = default
    ) => dbContext.Facilities.FirstOrDefaultAsync(facility => facility.Id == id, cancellationToken);

    public Task<Facility?> GetByNameAsync(
        string name,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = Facility.NormalizeName(name);
        return dbContext
            .Facilities.AsNoTracking()
            .FirstOrDefaultAsync(
                facility => facility.NormalizedName == normalized,
                cancellationToken
            );
    }

    public Task<bool> IsUsedAsync(long id, CancellationToken cancellationToken = default) =>
        dbContext.Facilities.AnyAsync(
            facility =>
                facility.Id == id && (facility.Schedules.Any() || facility.ScoutGroups.Any()),
            cancellationToken
        );

    public async Task<IReadOnlyList<TrainingModuleSession>> ListSessionsExceedingAsync(
        long id,
        int capacity,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .TrainingModuleSessions.AsNoTracking()
            .Include(session => session.TrainingModule)
            .Include(session => session.Status)
            .Include(session => session.Schedules)
            .Where(session =>
                (session.Capacity == null || session.Capacity > capacity)
                && session.Schedules.Any(block => block.FacilityId == id)
            )
            .ToListAsync(cancellationToken);

    public async Task AddAsync(Facility facility, CancellationToken cancellationToken = default)
    {
        dbContext.Facilities.Add(facility);
        await SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(Facility facility, CancellationToken cancellationToken = default)
    {
        dbContext.Facilities.Remove(facility);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException
                    is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation }
            )
        {
            throw new InvalidOperationException(
                $"El lugar '{facility.Name}' ya se usó; desactívalo en vez de eliminarlo."
            );
        }
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException
                    is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            )
        {
            throw new InvalidOperationException("Ya existe un lugar con ese nombre.");
        }
    }
}
