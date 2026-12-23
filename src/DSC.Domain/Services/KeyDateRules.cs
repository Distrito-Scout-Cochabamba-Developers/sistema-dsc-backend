using DSC.Domain.Entities;

namespace DSC.Domain.Services;

/// <summary>Parámetros del cálculo de fechas clave; los valores por defecto son los del procedimiento.</summary>
public sealed record KeyDateRules
{
    public const string WoodBadgeIAndIILevelCode = "IM I-II";

    /// <summary>Reunión límite del primer envío; en IM III, del último ciclo.</summary>
    public int DeadlineMeeting { get; init; } = 6;
    public int RoversDeadlineMeeting { get; init; } = 8;
    public int MeetingsPerCycle { get; init; } = 12;
    public int DaysBetweenMeetings { get; init; } = 7;

    /// <summary>Días desde el fin del ciclo hasta el límite del segundo envío.</summary>
    public int SecondSubmissionDays { get; init; } = 21;

    /// <summary>Años desde el inicio hasta el límite del tercer envío.</summary>
    public int ThirdSubmissionYears { get; init; } = 1;

    /// <summary>Días de anticipación con que una fecha clave pasa a estar por vencer.</summary>
    public int DueSoonDays { get; init; } = 7;
    public int WoodBadgeIAndIICycles { get; init; } = 1;
    public int WoodBadgeIIICycles { get; init; } = 2;

    public int DeadlineMeetingFor(string branchCode) =>
        branchCode == BranchCodes.Rovers ? RoversDeadlineMeeting : DeadlineMeeting;

    public int CyclesFor(string levelCode) =>
        levelCode switch
        {
            WoodBadgeIAndIILevelCode => WoodBadgeIAndIICycles,
            TrainingAdvisorEligibility.WoodBadgeIIILevelCode => WoodBadgeIIICycles,
            _ => throw new ArgumentOutOfRangeException(
                nameof(levelCode),
                levelCode,
                "El nivel no tiene cuadernillo."
            ),
        };
}
