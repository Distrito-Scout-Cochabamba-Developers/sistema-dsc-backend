using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Repositories;
using DSC.Domain.Services;
using Microsoft.Extensions.Logging;

namespace DSC.Application.Notifications;

/// <summary>
/// Recuerda las fechas clave al dirigente y a su asesor antes de vencer y al vencer. Cada cuadernillo va en su
/// transacción y se relee bloqueado: su vínculo o sus envíos pueden cambiar durante el recorrido.
/// </summary>
public sealed class KeyDateRemindersRule(
    IBookletKeyDatesQuery query,
    IBookletRepository booklets,
    INotificationPublisher publisher,
    IUnitOfWork unitOfWork,
    KeyDateRules rules,
    ILogger<KeyDateRemindersRule> logger
) : IDailyAlertRule
{
    public async Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var (from, to) = KeyDateReminderPolicy.RemindableDates(today, rules.DueSoonDays);
        foreach (var id in await query.ListIdsWithPendingDatesAsync(from, to, cancellationToken))
        {
            try
            {
                await unitOfWork.ExecuteInTransactionAsync(
                    ct => RemindAsync(id, today, ct),
                    cancellationToken
                );
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(
                    ex,
                    "Fallaron los recordatorios del cuadernillo {BookletId} del {Today}.",
                    id,
                    today
                );
            }
        }
    }

    private async Task<bool> RemindAsync(
        long bookletId,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        var booklet = await booklets.FindByIdForUpdateAsync(bookletId, cancellationToken);
        if (booklet is not { IsActive: true, KeyDates: { } dates })
            return false;

        var advisorId = booklet
            .Advisories.FirstOrDefault(a => a.Status == AdvisoryStatus.Accepted)
            ?.AdvisorPersonId;
        foreach (var (kind, date) in PendingDates(booklet, dates))
        {
            if (KeyDateReminderPolicy.For(date, today, rules.DueSoonDays) is not { } reminder)
                continue;
            await publisher.PublishAsync(
                KeyDateNotifications.ToLeader(booklet, kind, date, reminder),
                [booklet.LeaderPersonId],
                cancellationToken
            );
            if (advisorId is { } advisor)
                await publisher.PublishAsync(
                    KeyDateNotifications.ToAdvisor(booklet, kind, date, reminder),
                    [advisor],
                    cancellationToken
                );
        }
        return true;
    }

    private static IEnumerable<(KeyDateKind Kind, DateOnly Date)> PendingDates(
        Booklet booklet,
        KeyDates dates
    )
    {
        yield return (KeyDateKind.CycleEnd, dates.CycleEnd);
        if (booklet.FirstSubmittedOn(2) is null)
            yield return (KeyDateKind.SecondSubmission, dates.SecondSubmission);
        if (booklet.FirstSubmittedOn(3) is null)
            yield return (KeyDateKind.ThirdSubmission, dates.ThirdSubmission);
    }
}
