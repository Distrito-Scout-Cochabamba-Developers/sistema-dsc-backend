using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DSC.Infrastructure.Persistence.Repositories;

public class PriorModuleRecordRepository(ScoutDbContext dbContext) : IPriorModuleRecordRepository
{
    public Task<bool> LeaderExistsAsync(long personId, CancellationToken cancellationToken) =>
        dbContext.ScoutLeaders.AnyAsync(x => x.PersonId == personId, cancellationToken);

    public Task<bool> ModuleExistsAsync(long moduleId, CancellationToken cancellationToken) =>
        dbContext.TrainingModules.AnyAsync(x => x.Id == moduleId, cancellationToken);

    public Task<Person?> FindUserPersonAsync(long userId, CancellationToken cancellationToken) =>
        dbContext
            .Users.AsNoTracking()
            .Where(x => x.Id == userId)
            .Select(x => x.Person)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(PriorModuleRecord record, CancellationToken cancellationToken)
    {
        dbContext.PriorModuleRecords.Add(record);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: PriorModuleRecordConfiguration.CertificateIndex
                            or PriorModuleRecordConfiguration.ModuleDateIndex
                    } unique
            )
        {
            dbContext.ChangeTracker.Clear();
            throw unique.ConstraintName == PriorModuleRecordConfiguration.CertificateIndex
                ? new PriorModuleCertificateAlreadyUsedException()
                : new DuplicatePriorModuleException();
        }
    }

    public Task<long?> FindOwnerByCertificateAsync(
        long fileId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .PriorModuleRecords.Where(x => x.CertificateFileId == fileId)
            .Select(x => (long?)x.PersonId)
            .FirstOrDefaultAsync(cancellationToken);
}
