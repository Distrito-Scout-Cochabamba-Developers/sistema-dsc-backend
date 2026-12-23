using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

/// <summary>Consultas de envíos con sus archivos; el alta se hace a través del cuadernillo.</summary>
public interface ISubmissionRepository
{
    Task<Submission?> FindByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Todas las versiones, por número y versión.</summary>
    Task<IReadOnlyList<Submission>> ListByBookletAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    );
}
