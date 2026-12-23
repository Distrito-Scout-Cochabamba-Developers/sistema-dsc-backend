using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface IBookletRepository
{
    Task<Booklet?> FindByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloquea la fila del cuadernillo (<c>FOR UPDATE</c>) dentro de la transacción actual y carga
    /// el agregado para modificarlo sin carreras.
    /// </summary>
    Task<Booklet?> FindByIdForUpdateAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloquea varios cuadernillos en orden ascendente de identificador para evitar interbloqueos.
    /// </summary>
    Task LockManyForUpdateAsync(
        IEnumerable<long> bookletIds,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<Booklet>> ListByLeaderAsync(
        long leaderPersonId,
        CancellationToken cancellationToken = default
    );

    void Add(Booklet booklet);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
