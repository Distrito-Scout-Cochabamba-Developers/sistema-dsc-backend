namespace DSC.Domain.Services;

/// <summary>Fechas clave estimadas de la práctica supervisada. Solo informan: nunca bloquean un envío.</summary>
public sealed record KeyDates(
    DateOnly StartDate,
    DateOnly CycleEnd,
    DateOnly SecondSubmission,
    DateOnly ThirdSubmission
);

public static class KeyDateCalculator
{
    /// <param name="firstSubmission">Fecha del primer envío en Bolivia; se toma como la reunión límite.</param>
    public static KeyDates Calculate(
        DateOnly firstSubmission,
        string levelCode,
        string branchCode,
        KeyDateRules rules
    )
    {
        var cycles = rules.CyclesFor(levelCode);
        var deadlineMeeting =
            (cycles - 1) * rules.MeetingsPerCycle + rules.DeadlineMeetingFor(branchCode);
        var lastMeeting = cycles * rules.MeetingsPerCycle;

        // De la reunión 1 a la reunión n hay n - 1 intervalos.
        var start = firstSubmission.AddDays(-(deadlineMeeting - 1) * rules.DaysBetweenMeetings);
        var cycleEnd = start.AddDays((lastMeeting - 1) * rules.DaysBetweenMeetings);

        return new KeyDates(
            start,
            cycleEnd,
            cycleEnd.AddDays(rules.SecondSubmissionDays),
            start.AddYears(rules.ThirdSubmissionYears)
        );
    }
}
