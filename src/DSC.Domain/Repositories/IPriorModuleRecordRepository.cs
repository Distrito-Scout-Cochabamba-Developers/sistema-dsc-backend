using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface IPriorModuleRecordRepository
{
    Task<bool> LeaderExistsAsync(long personId, CancellationToken cancellationToken);

    Task<bool> ModuleExistsAsync(long moduleId, CancellationToken cancellationToken);

    Task<Person?> FindUserPersonAsync(long userId, CancellationToken cancellationToken);

    /// <exception cref="DSC.Domain.Exceptions.PriorModuleCertificateAlreadyUsedException">409</exception>
    /// <exception cref="DSC.Domain.Exceptions.DuplicatePriorModuleException">409</exception>
    Task AddAsync(PriorModuleRecord record, CancellationToken cancellationToken);

    /// <returns>El <c>personId</c> del dirigente cuyo registro usa el certificado, o nulo si no está vinculado.</returns>
    Task<long?> FindOwnerByCertificateAsync(long fileId, CancellationToken cancellationToken);
}
