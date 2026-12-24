namespace DSC.Domain.Services;

/// <param name="ScoutGroupId">Grupo scout actual, o nulo si no tiene uno vigente.</param>
/// <param name="LedBranchCodes">Ramas que dirige o dirigió.</param>
/// <param name="ActiveReviews">Cuadernillos asignados sin nivel confirmado ni marcados como no aprobados.</param>
public sealed record ReviewerCandidate(
    long PersonId,
    long? ScoutGroupId,
    IReadOnlyCollection<string> LedBranchCodes,
    int ActiveReviews
);

/// <summary>Preferencias al elegir revisor; ordenan a los candidatos, pero no excluyen a ninguno.</summary>
/// <param name="LeaderScoutGroupId">Grupo scout actual del dirigente, o nulo si no tiene uno vigente.</param>
/// <param name="BranchCode">Rama confirmada del cuadernillo.</param>
public sealed record ReviewerPreferences(long? LeaderScoutGroupId, string BranchCode)
{
    public bool IsSameScoutGroup(ReviewerCandidate candidate) =>
        LeaderScoutGroupId is { } group && candidate.ScoutGroupId == group;

    public bool HasLedBranch(ReviewerCandidate candidate) =>
        candidate.LedBranchCodes.Contains(BranchCode);
}

/// <summary>
/// Elige el revisor de un cuadernillo: otro grupo scout, rama dirigida, menos revisiones activas y azar.
/// Quién puede revisar lo decide <see cref="Entities.Booklet.CanAssignAutomatically"/>.
/// </summary>
public static class ReviewerSelector
{
    /// <param name="candidates">Miembros de la Comisión Revisora que pueden revisar el cuadernillo.</param>
    /// <returns>El mejor candidato, o nulo si no queda ninguno.</returns>
    public static ReviewerCandidate? Select(
        ReviewerPreferences preferences,
        IEnumerable<ReviewerCandidate> candidates,
        Random random
    )
    {
        var best = candidates
            .GroupBy(candidate =>
                (
                    SameGroup: preferences.IsSameScoutGroup(candidate),
                    OtherBranch: !preferences.HasLedBranch(candidate),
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
}
