using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface IAdvisoryRepository
{
    /// <summary>Solo lectura: modificar lo devuelto no guarda nada.</summary>
    Task<Advisory?> FindByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloquea la fila del cuadernillo asociado (<c>FOR UPDATE</c>) dentro de la transacción actual
    /// y carga el vínculo con su cuadernillo e historial de cambios, siempre con valores frescos.
    /// Llámalo antes de modificarlos: descarta los cambios sin guardar de copias anteriores.
    /// </summary>
    Task<Advisory?> FindByIdForUpdateAsync(long id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Advisory>> ListByBookletAsync(
        long bookletId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Todos los vínculos, o solo los de un cuadernillo; la solicitud más reciente primero.</summary>
    Task<IReadOnlyList<Advisory>> ListAsync(
        long? bookletId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Las del asesor, con los envíos de cada cuadernillo; la solicitud más reciente primero.</summary>
    Task<IReadOnlyList<Advisory>> ListByAdvisorAsync(
        long advisorPersonId,
        CancellationToken cancellationToken = default
    );

    Task<bool> ExistsForAdvisorAsync(
        long advisorPersonId,
        CancellationToken cancellationToken = default
    );

    void Add(Advisory advisory);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
