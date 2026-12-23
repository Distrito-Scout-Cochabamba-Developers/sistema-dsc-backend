using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.Domain.Services;

public sealed record BookletProgressSnapshot(
    string LevelCode,
    BookletStatus Status,
    bool HasThirdSubmission
)
{
    public bool IsActive =>
        Status is not (BookletStatus.LevelConfirmed or BookletStatus.NotApproved);

    /// <summary>
    /// "Tercer envío hecho" (68 E5): existe un envío número 3 (o el cuadernillo ya tiene el tercero aprobado).
    /// </summary>
    public bool HasThirdSubmissionMade =>
        HasThirdSubmission || Status == BookletStatus.ThirdSubmissionApproved;
}

public sealed record BookletStartEligibility(
    bool CanStart,
    string? LevelCode,
    BookletStartBlockedReason? BlockedReason
)
{
    public static BookletStartEligibility Allowed(string levelCode) => new(true, levelCode, null);

    public static BookletStartEligibility Blocked(BookletStartBlockedReason reason) =>
        new(false, null, reason);

    public string EnsureAllowed() =>
        CanStart
            ? LevelCode!
            : throw BlockedReason switch
            {
                BookletStartBlockedReason.LevelCompleted => new BookletLevelCompletedException(),
                BookletStartBlockedReason.ThirdSubmissionRequired =>
                    new BookletThirdSubmissionRequiredException(),
                BookletStartBlockedReason.BookletActive => new BookletAlreadyActiveException(),
                _ => new BookletAlreadyActiveException(),
            };
}

/// <summary>
/// Reglas de inicio de cuadernillo (historia 4.1): nivel automático según niveles vigentes de
/// Programa de Jóvenes y límite de cuadernillos activos con la excepción del tercer envío de IM I-II.
/// </summary>
public static class BookletStartPolicy
{
    public const string WoodBadgeI_IILevelCode = "IM I-II";
    public const string WoodBadgeIIILevelCode = TrainingAdvisorEligibility.WoodBadgeIIILevelCode;

    public static BookletStartEligibility Evaluate(
        IEnumerable<ScoutLeaderTrainingLevel> leaderLevels,
        IEnumerable<BookletProgressSnapshot> leaderBooklets
    ) =>
        EvaluateCurrentLevelCodes(
            leaderLevels.Where(level => level.IsCurrent).Select(level => level.TrainingLevel.Code),
            leaderBooklets
        );

    public static BookletStartEligibility EvaluateCurrentLevelCodes(
        IEnumerable<string> currentLevelCodes,
        IEnumerable<BookletProgressSnapshot> leaderBooklets
    )
    {
        var held = currentLevelCodes.ToHashSet(StringComparer.Ordinal);
        var hasImIII = held.Contains(WoodBadgeIIILevelCode);
        var hasImI_II = held.Contains(WoodBadgeI_IILevelCode);

        if (hasImIII)
            return BookletStartEligibility.Blocked(BookletStartBlockedReason.LevelCompleted);

        // El repositorio entrega los cuadernillos del más reciente al más antiguo.
        var history = leaderBooklets.ToArray();
        var active = history.Where(b => b.IsActive).ToArray();

        if (active.Any(b => b.LevelCode == WoodBadgeIIILevelCode))
        {
            if (
                !hasImI_II
                && !active.Any(b => b.LevelCode == WoodBadgeI_IILevelCode)
                && history.FirstOrDefault(b => b.LevelCode == WoodBadgeI_IILevelCode)?.Status
                    == BookletStatus.NotApproved
            )
                return BookletStartEligibility.Allowed(WoodBadgeI_IILevelCode);
            return BookletStartEligibility.Blocked(BookletStartBlockedReason.BookletActive);
        }

        var activeImI_II = active.FirstOrDefault(b => b.LevelCode == WoodBadgeI_IILevelCode);
        if (activeImI_II is not null)
        {
            if (activeImI_II.HasThirdSubmissionMade)
                return BookletStartEligibility.Allowed(WoodBadgeIIILevelCode);

            return BookletStartEligibility.Blocked(
                hasImI_II
                    ? BookletStartBlockedReason.BookletActive
                    : BookletStartBlockedReason.ThirdSubmissionRequired
            );
        }

        if (active.Length > 0)
            return BookletStartEligibility.Blocked(BookletStartBlockedReason.BookletActive);

        return BookletStartEligibility.Allowed(
            hasImI_II ? WoodBadgeIIILevelCode : WoodBadgeI_IILevelCode
        );
    }
}
