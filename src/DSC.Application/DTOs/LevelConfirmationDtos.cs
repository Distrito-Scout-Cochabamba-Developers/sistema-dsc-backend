namespace DSC.Application.DTOs;

/// <param name="Branch">Rama confirmada en el primer envío.</param>
/// <param name="ScoutGroup">Nombre del grupo actual del dirigente.</param>
/// <param name="Advisor">Asesor con vínculo vigente.</param>
/// <param name="ApprovedAt">Cuándo se aprobó el tercer envío.</param>
/// <param name="ModuleCheck">Cotejo guardado con el tercer envío aprobado.</param>
public record class PendingConfirmationDto(
    long BookletId,
    PersonRefDto Leader,
    string LevelCode,
    string LevelName,
    BranchDto? Branch,
    string? ScoutGroup,
    PersonRefDto? Advisor,
    DateTime ApprovedAt,
    ModuleCheckDto ModuleCheck
);

/// <param name="Decision"><c>CONFIRM</c> o <c>NOT_YET</c>.</param>
public record class LevelDecisionDto(long BookletId, string? Decision);

public record class ConfirmLevelsDto(IReadOnlyList<LevelDecisionDto?>? Decisions);

public record class ConfirmLevelsResultDto(
    IReadOnlyList<long> ConfirmedBookletIds,
    IReadOnlyList<long> PendingBookletIds
);
