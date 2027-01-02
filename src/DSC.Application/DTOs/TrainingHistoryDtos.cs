namespace DSC.Application.DTOs;

public record class TrainingHistoryDto(
    TrainingHistoryLeaderDto Leader,
    DateOnly AsOf,
    IReadOnlyList<TrainingHistoryLevelDto> Levels,
    IReadOnlyList<TrainingHistoryModuleDto> Modules,
    IReadOnlyList<TrainingHistoryTaughtModuleDto> TaughtModules,
    IReadOnlyList<RoverProgrammingDto> RoverProgrammings
);

/// <summary>Participación previa como Rover sin cuenta, independiente de la aprobación del módulo.</summary>
public record RoverProgrammingDto(
    long ProgrammingId,
    string ModuleName,
    IReadOnlyList<RoverAttendanceDto> Sessions
);

/// <summary>Asistencia por sesión. Un valor nulo indica que todavía no hay anotación.</summary>
public record RoverAttendanceDto(short PartNumber, DateOnly Date, bool? Present);

/// <summary>Módulo en el que el dirigente es disertante; una sesión de hoy aún cuenta como pendiente.</summary>
public record class TrainingHistoryTaughtModuleDto(
    long ModuleId,
    string ModuleName,
    int DeliveredSessions,
    DateOnly? LastDeliveredOn,
    int PendingSessions,
    DateOnly? NextSessionOn
);

public record class TrainingHistoryLeaderDto(long PersonId, string FullName, string Ci);

public record class TrainingHistoryLevelDto(
    string LevelCode,
    string LevelName,
    string LineCode,
    DateOnly GrantedOn,
    DateTime GrantedAt,
    string Origin,
    PersonRefDto GrantedBy
);

public record class UsedInLevelDto(string LevelCode, DateOnly ConfirmedOn);

/// <param name="UsedInLevels">
/// Niveles vigentes que respaldó, del más reciente al más antiguo. Un obligatorio puede respaldar varios.
/// </param>
/// <param name="PresentableToday">Orientación general; la elegibilidad para un nivel la da el cotejo.</param>
/// <param name="ReservedForLevelCode">
/// Nivel del cuadernillo activo cuyo último tercer envío incluye el módulo como voluntario.
/// </param>
public record class TrainingHistoryModuleDto(
    long ModuleId,
    string ModuleName,
    IReadOnlyList<string> LineCodes,
    string Kind,
    IReadOnlyList<string> MandatoryForLevelCodes,
    bool Approved,
    DateOnly? ApprovalDate,
    bool PresentableToday,
    IReadOnlyList<UsedInLevelDto> UsedInLevels,
    string? ReservedForLevelCode,
    string Origin,
    PersonRefDto? RegisteredBy,
    long? CertificateFileId
);
