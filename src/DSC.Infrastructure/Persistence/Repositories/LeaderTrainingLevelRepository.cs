using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.ValueObjects;
using DSC.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence.Repositories;

public class LeaderTrainingLevelRepository(ScoutDbContext dbContext)
    : ILeaderTrainingLevelRepository
{
    public async Task<IReadOnlyList<ScoutLeaderTrainingLevel>> ListByPersonAsync(
        long personId,
        CancellationToken cancellationToken
    ) =>
        await WithDetails()
            .Where(x => x.PersonId == personId)
            .OrderBy(x => x.WithdrawnAt != null)
            .ThenByDescending(x => x.GrantedOn)
            .ThenBy(x => x.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public Task<ScoutLeaderTrainingLevel?> FindCurrentAsync(
        long personId,
        TrainingLevelId levelId,
        CancellationToken cancellationToken
    ) =>
        dbContext.ScoutLeaderTrainingLevels.SingleOrDefaultAsync(
            x => x.PersonId == personId && x.TrainingLevelId == levelId && x.WithdrawnAt == null,
            cancellationToken
        );

    public Task<ScoutLeaderTrainingLevel?> FindByIdAsync(
        long personId,
        long id,
        CancellationToken cancellationToken
    ) =>
        dbContext.ScoutLeaderTrainingLevels.SingleOrDefaultAsync(
            x => x.Id == id && x.PersonId == personId,
            cancellationToken
        );

    public Task<ScoutLeaderTrainingLevel?> FindWithDetailsAsync(
        long personId,
        long id,
        CancellationToken cancellationToken
    ) =>
        WithDetails()
            .SingleOrDefaultAsync(x => x.Id == id && x.PersonId == personId, cancellationToken);

    private IQueryable<ScoutLeaderTrainingLevel> WithDetails() =>
        dbContext
            .ScoutLeaderTrainingLevels.AsNoTracking()
            .Include(x => x.TrainingLevel)
                .ThenInclude(level => level.TrainingLine)
            .Include(x => x.GrantedByUser)
                .ThenInclude(user => user.Person)
            .Include(x => x.WithdrawnByUser)
                .ThenInclude(user => user!.Person);

    public void Add(ScoutLeaderTrainingLevel level) =>
        dbContext.ScoutLeaderTrainingLevels.Add(level);

    public void AddConfirmation(LevelConfirmation confirmation) =>
        dbContext.LevelConfirmations.Add(confirmation);

    public Task<long?> FindOwnerByCertificateAsync(
        long fileId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .ScoutLeaderTrainingLevels.Where(x => x.CertificateFileId == fileId)
            .Select(x => (long?)x.PersonId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: ScoutLeaderTrainingLevelConfiguration.CurrentLevelIndex
                            or ScoutLeaderTrainingLevelConfiguration.CertificateIndex
                    } unique
            )
        {
            dbContext.ChangeTracker.Clear();
            throw unique.ConstraintName == ScoutLeaderTrainingLevelConfiguration.CertificateIndex
                ? new TrainingLevelCertificateAlreadyUsedException()
                : new TrainingLevelAlreadyGrantedException();
        }
    }
}
