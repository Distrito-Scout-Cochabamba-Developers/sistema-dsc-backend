using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

/// <summary>
/// Membresías de la Comisión Revisora. Las lecturas <c>ForUpdate</c> y el bloqueo exigen una transacción
/// (<c>IUnitOfWork</c>) y devuelven entidades cuyos cambios guarda <see cref="SaveAsync"/>; el resto es solo lectura.
/// </summary>
public interface IReviewCommissionRepository
{
    /// <summary>
    /// Bloqueo único de la Comisión Revisora hasta el fin de la transacción: se toma antes que cualquier
    /// cuadernillo para seleccionar o reasignar un revisor y para dar de baja a un miembro.
    /// </summary>
    Task LockAsync(CancellationToken cancellationToken);

    Task<ReviewCommissionMembership?> FindForUpdateAsync(
        long id,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<ReviewCommissionMembership>> ListByPersonForUpdateAsync(
        long personId,
        CancellationToken cancellationToken
    );

    /// <summary>Invitaciones pendientes cuyo plazo ya terminó.</summary>
    Task<IReadOnlyList<ReviewCommissionMembership>> ListOverdueForUpdateAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken
    );

    /// <exception cref="DSC.Domain.Exceptions.AlreadyInReviewCommissionException">409</exception>
    Task AddAsync(ReviewCommissionMembership membership, CancellationToken cancellationToken);

    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>Membresía por id con personas e historial cargados (solo lectura).</summary>
    Task<ReviewCommissionMembership?> FindByIdAsync(long id, CancellationToken cancellationToken);

    /// <summary>Todas las membresías, la invitación más reciente primero.</summary>
    Task<IReadOnlyList<ReviewCommissionMembership>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Invitaciones que la persona todavía puede responder.</summary>
    Task<IReadOnlyList<ReviewCommissionMembership>> ListAnswerableByPersonAsync(
        long personId,
        DateTime nowUtc,
        CancellationToken cancellationToken
    );

    /// <summary>Personas que pueden recibir asignaciones.</summary>
    Task<IReadOnlyList<long>> ListMemberPersonIdsAsync(CancellationToken cancellationToken);

    Task<bool> IsMemberAsync(long personId, CancellationToken cancellationToken);
}
