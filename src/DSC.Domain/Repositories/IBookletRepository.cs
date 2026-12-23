using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface IBookletRepository
{
    /// <summary>Solo lectura: modificar lo devuelto no guarda nada.</summary>
    Task<Booklet?> FindByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloquea la fila del cuadernillo (<c>FOR UPDATE</c>) dentro de la transacción actual y carga
    /// el agregado, siempre con valores frescos, para modificarlo sin carreras. Llámalo antes de modificar
    /// el cuadernillo: descarta los cambios sin guardar de copias anteriores.
    /// </summary>
    Task<Booklet?> FindByIdForUpdateAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloquea varios cuadernillos en orden ascendente de identificador para evitar interbloqueos.
    /// </summary>
    Task LockManyForUpdateAsync(
        IEnumerable<long> bookletIds,
        CancellationToken cancellationToken = default
    );

    /// <summary>Dirigentes de los cuadernillos, sin repetir y por id ascendente. Omite los que no existen.</summary>
    Task<IReadOnlyList<long>> ListLeaderIdsAsync(
        IReadOnlyCollection<long> bookletIds,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<Booklet>> ListByLeaderAsync(
        long leaderPersonId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Cuadernillo al que pertenece un archivo de envío. Solo lectura.</summary>
    Task<Booklet?> FindBySubmissionFileAsync(
        long fileId,
        CancellationToken cancellationToken = default
    );

    void Add(Booklet booklet);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
