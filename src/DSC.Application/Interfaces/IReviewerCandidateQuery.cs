using DSC.Domain.Services;

namespace DSC.Application.Interfaces;

/// <summary>Candidato con los datos que se muestran al elegirlo a mano.</summary>
public sealed record ReviewerCandidateDetails(
    ReviewerCandidate Candidate,
    string FullName,
    string? ScoutGroup
);

/// <summary>Datos para elegir revisor. Léelos con la Comisión Revisora bloqueada para que la carga sea la real.</summary>
public interface IReviewerCandidateQuery
{
    /// <summary>Miembros que aceptaron la invitación, con su grupo, ramas y revisiones activas.</summary>
    Task<IReadOnlyList<ReviewerCandidate>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Los mismos miembros, con su nombre y el de su grupo.</summary>
    Task<IReadOnlyList<ReviewerCandidateDetails>> ListDetailsAsync(
        CancellationToken cancellationToken
    );

    /// <summary>Grupo scout actual de la persona, o nulo si no tiene uno vigente.</summary>
    Task<long?> GetCurrentScoutGroupIdAsync(long personId, CancellationToken cancellationToken);
}
