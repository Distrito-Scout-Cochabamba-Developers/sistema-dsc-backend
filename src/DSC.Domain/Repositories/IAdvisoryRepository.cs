using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface IAdvisoryRepository
{
    Task<Advisory?> FindByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloquea la fila del cuadernillo asociado (<c>FOR UPDATE</c>) dentro de la transacción actual
    /// y carga el vínculo con su cuadernillo e historial de cambios.
    /// </summary>
    Task<Advisory?> FindByIdForUpdateAsync(long id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Advisory>> ListByBookletAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<Advisory>> ListByAdvisorAsync(
        long advisorPersonId,
        CancellationToken cancellationToken = default
    );

    void Add(Advisory advisory);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
