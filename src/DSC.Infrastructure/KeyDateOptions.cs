using System.Globalization;
using DSC.Domain.Services;
using Microsoft.Extensions.Configuration;

namespace DSC.Infrastructure;

/// <summary>Lee <see cref="KeyDateRules"/> de la sección <c>KeyDates</c>; lo que falte usa su valor por defecto.</summary>
public static class KeyDateOptions
{
    private const string Section = "KeyDates";

    public static KeyDateRules From(IConfiguration configuration)
    {
        var defaults = new KeyDateRules();
        var rules = new KeyDateRules
        {
            DeadlineMeeting = Read(nameof(KeyDateRules.DeadlineMeeting), defaults.DeadlineMeeting),
            RoversDeadlineMeeting = Read(
                nameof(KeyDateRules.RoversDeadlineMeeting),
                defaults.RoversDeadlineMeeting
            ),
            MeetingsPerCycle = Read(
                nameof(KeyDateRules.MeetingsPerCycle),
                defaults.MeetingsPerCycle
            ),
            DaysBetweenMeetings = Read(
                nameof(KeyDateRules.DaysBetweenMeetings),
                defaults.DaysBetweenMeetings
            ),
            SecondSubmissionDays = Read(
                nameof(KeyDateRules.SecondSubmissionDays),
                defaults.SecondSubmissionDays
            ),
            ThirdSubmissionYears = Read(
                nameof(KeyDateRules.ThirdSubmissionYears),
                defaults.ThirdSubmissionYears
            ),
            DueSoonDays = Read(nameof(KeyDateRules.DueSoonDays), defaults.DueSoonDays),
            WoodBadgeIAndIICycles = Read(
                nameof(KeyDateRules.WoodBadgeIAndIICycles),
                defaults.WoodBadgeIAndIICycles
            ),
            WoodBadgeIIICycles = Read(
                nameof(KeyDateRules.WoodBadgeIIICycles),
                defaults.WoodBadgeIIICycles
            ),
        };
        EnsureWithinCycle(nameof(KeyDateRules.DeadlineMeeting), rules.DeadlineMeeting);
        EnsureWithinCycle(nameof(KeyDateRules.RoversDeadlineMeeting), rules.RoversDeadlineMeeting);
        return rules;

        int Read(string name, int fallback)
        {
            var value = configuration[$"{Section}:{name}"];
            if (string.IsNullOrWhiteSpace(value))
                return fallback;
            return
                int.TryParse(
                    value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var parsed
                )
                && parsed > 0
                ? parsed
                : throw new InvalidOperationException(
                    $"{Section}:{name} debe ser un número entero mayor que cero."
                );
        }

        void EnsureWithinCycle(string name, int meeting)
        {
            if (meeting > rules.MeetingsPerCycle)
                throw new InvalidOperationException(
                    $"{Section}:{name} no puede superar {Section}:{nameof(KeyDateRules.MeetingsPerCycle)}."
                );
        }
    }
}
