using DSC.Domain.Services;

namespace DSC.Application.Interfaces;

/// <summary>Datos para elegir revisor. Léelos con la Comisión Revisora bloqueada para que la carga sea la real.</summary>
public interface IReviewerCandidateQuery
{
    /// <summary>Miembros que aceptaron la invitación, con su grupo, ramas y revisiones activas.</summary>
    Task<IReadOnlyList<ReviewerCandidate>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Grupo scout actual de la persona, o nulo si no tiene uno vigente.</summary>
    Task<long?> GetCurrentScoutGroupIdAsync(long personId, CancellationToken cancellationToken);
}
