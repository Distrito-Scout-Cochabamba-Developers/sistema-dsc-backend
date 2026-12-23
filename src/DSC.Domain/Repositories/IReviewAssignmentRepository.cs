using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

/// <summary>Consultas de asignaciones de revisor; los cambios se hacen a través del cuadernillo bloqueado.</summary>
public interface IReviewAssignmentRepository
{
    /// <summary>Cuadernillo de la asignación, que nunca cambia, o nulo si no existe.</summary>
    Task<long?> FindBookletIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cuadernillos sin cerrar que la persona tiene asignados, por id. Para que no cambien por reasignaciones,
    /// llámalo con la Comisión Revisora bloqueada.
    /// </summary>
    Task<IReadOnlyList<long>> ListActiveBookletIdsAsync(
        long reviewerPersonId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Todas las asignaciones de la persona con su cuadernillo y envíos, la más reciente primero.</summary>
    Task<IReadOnlyList<ReviewAssignment>> ListByReviewerAsync(
        long reviewerPersonId,
        CancellationToken cancellationToken = default
    );
}
