namespace DSC.Domain.Services;

/// <param name="ScoutGroupId">Grupo scout actual, o nulo si no tiene uno vigente.</param>
/// <param name="LedBranchCodes">Ramas que dirige o dirigió.</param>
/// <param name="ActiveReviews">Cuadernillos asignados sin nivel confirmado ni marcados como no aprobados.</param>
public sealed record ReviewerCandidate(
    long PersonId,
    long? ScoutGroupId,
    IReadOnlyCollection<string> LedBranchCodes,
    int ActiveReviews,
    string FullName = "",
    string? ScoutGroup = null
);

/// <param name="AdvisorPersonId">Asesor Personal de Formación del cuadernillo; nulo si no tiene uno vigente.</param>
/// <param name="SubmittedByPersonIds">Quienes hicieron algún envío del cuadernillo.</param>
/// <param name="RejectedByPersonIds">Quienes ya rechazaron este cuadernillo.</param>
public sealed record ReviewerSelectionRequest(
    long LeaderPersonId,
    long? AdvisorPersonId,
    long? LeaderScoutGroupId,
    string BranchCode,
    IReadOnlyCollection<long> SubmittedByPersonIds,
    IReadOnlyCollection<long> RejectedByPersonIds
);

/// <summary>
/// Elige el revisor de un cuadernillo: otro grupo scout, rama dirigida, menos revisiones activas y azar.
/// Son preferencias, no requisitos; solo excluyen al dirigente, a su asesor, a quien
/// hizo algún envío y a quien ya rechazó.
/// </summary>
public static class ReviewerSelector
{
    /// <param name="candidates">Miembros de la Comisión Revisora que aceptaron la invitación.</param>
    /// <returns>El mejor candidato, o nulo si no queda ninguno.</returns>
    public static ReviewerCandidate? Select(
        ReviewerSelectionRequest request,
        IEnumerable<ReviewerCandidate> candidates,
        Random random
    )
    {
        var best = candidates
            .Where(candidate => IsAllowed(request, candidate))
            .GroupBy(candidate =>
                (
                    SameGroup: request.LeaderScoutGroupId is { } group
                        && candidate.ScoutGroupId == group,
                    OtherBranch: !candidate.LedBranchCodes.Contains(request.BranchCode),
                    candidate.ActiveReviews
                )
            )
            .MinBy(tied => tied.Key);
        if (best is null)
            return null;

        // Orden estable: con la misma semilla el resultado no depende del orden de la consulta.
        var tiedCandidates = best.OrderBy(candidate => candidate.PersonId).ToArray();
        return tiedCandidates[random.Next(tiedCandidates.Length)];
    }

    private static bool IsAllowed(ReviewerSelectionRequest request, ReviewerCandidate candidate) =>
        candidate.PersonId != request.LeaderPersonId
        && candidate.PersonId != request.AdvisorPersonId
        && !request.SubmittedByPersonIds.Contains(candidate.PersonId)
        && !request.RejectedByPersonIds.Contains(candidate.PersonId);
}
