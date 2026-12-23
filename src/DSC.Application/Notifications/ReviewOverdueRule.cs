using DSC.Application.Authorization;
using DSC.Application.Interfaces;
using DSC.Application.ReviewCommission;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

namespace DSC.Application.Notifications;

/// <summary>
/// Alerta de los envíos sin revisar pasado el plazo a su revisor vigente y a los Responsables de Formación
/// Distrital. Cada cuadernillo va en su transacción: el fallo de uno no detiene a los demás.
/// </summary>
public sealed class ReviewOverdueRule(
    ISubmissionRepository submissions,
    IBookletRepository booklets,
    IRoleHolderQuery roleHolders,
    INotificationPublisher notifications,
    IUnitOfWork unitOfWork,
    ReviewCommissionOptions options
) : IDailyAlertRule
{
    public async Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var bookletIds = await submissions.ListBookletIdsUnderReviewSinceBeforeAsync(
            today.AddDays(-options.ReviewDays).ToBoliviaDayStartUtc(),
            cancellationToken
        );
        var failures = new List<Exception>();
        foreach (var bookletId in bookletIds)
        {
            try
            {
                await unitOfWork.ExecuteInTransactionAsync(
                    ct => AlertAsync(bookletId, today, ct),
                    cancellationToken
                );
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                failures.Add(
                    new InvalidOperationException(
                        $"No se pudo alertar la revisión del cuadernillo {bookletId}.",
                        ex
                    )
                );
            }
        }
        // El proceso diario registra el error de la regla.
        if (failures.Count > 0)
            throw new AggregateException(failures);
    }

    private async Task<bool> AlertAsync(
        long bookletId,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        // Se relee con el cuadernillo bloqueado: pudo revisarse o cambiar de revisor desde la consulta.
        var booklet = await booklets.FindByIdForUpdateAsync(bookletId, cancellationToken);
        if (
            booklet is not { IsActive: true, SubmissionUnderReview: { } submission }
            || !submission.IsReviewOverdue(today, options.ReviewDays)
        )
            return false;

        var reviewerId = booklet.CurrentReviewAssignment?.ReviewerPersonId;
        if (reviewerId is { } recipient)
            await notifications.PublishAsync(
                SubmissionNotifications.ReviewOverdueToReviewer(
                    booklet,
                    submission,
                    options.ReviewDays
                ),
                [recipient],
                cancellationToken
            );
        var managers = await roleHolders.ListActivePersonIdsAsync(
            SystemRoles.DistrictTrainingManager,
            today,
            cancellationToken
        );
        await notifications.PublishAsync(
            SubmissionNotifications.ReviewOverdueToManagers(
                booklet,
                submission,
                options.ReviewDays
            ),
            [.. managers.Where(id => id != reviewerId)],
            cancellationToken
        );
        return true;
    }
}
