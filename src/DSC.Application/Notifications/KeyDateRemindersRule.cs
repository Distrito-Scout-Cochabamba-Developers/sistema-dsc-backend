using DSC.Application.Interfaces;
using DSC.Domain.Services;

namespace DSC.Application.Notifications;

/// <summary>Recuerda las fechas clave al dirigente y a su asesor antes de vencer y al vencer.</summary>
public sealed class KeyDateRemindersRule(
    IBookletKeyDatesQuery query,
    INotificationPublisher publisher,
    KeyDateRules rules
) : IDailyAlertRule
{
    public async Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var (from, to) = KeyDateReminderPolicy.RemindableDates(today, rules.DueSoonDays);
        foreach (var booklet in await query.ListWithPendingDatesAsync(from, to, cancellationToken))
        foreach (var (kind, date) in PendingDates(booklet))
            if (KeyDateReminderPolicy.For(date, today, rules.DueSoonDays) is { } reminder)
                await RemindAsync(booklet, kind, date, reminder, cancellationToken);
    }

    private async Task RemindAsync(
        BookletKeyDates booklet,
        KeyDateKind kind,
        DateOnly date,
        KeyDateReminder reminder,
        CancellationToken cancellationToken
    )
    {
        await publisher.PublishAsync(
            KeyDateNotifications.ToLeader(booklet, kind, date, reminder),
            [booklet.Leader.Id],
            cancellationToken
        );
        if (booklet.AdvisorPersonId is { } advisor)
            await publisher.PublishAsync(
                KeyDateNotifications.ToAdvisor(booklet, kind, date, reminder),
                [advisor],
                cancellationToken
            );
    }

    private static IEnumerable<(KeyDateKind Kind, DateOnly Date)> PendingDates(
        BookletKeyDates booklet
    )
    {
        yield return (KeyDateKind.CycleEnd, booklet.Dates.CycleEnd);
        if (!booklet.SecondSubmissionMade)
            yield return (KeyDateKind.SecondSubmission, booklet.Dates.SecondSubmission);
        if (!booklet.ThirdSubmissionMade)
            yield return (KeyDateKind.ThirdSubmission, booklet.Dates.ThirdSubmission);
    }
}
