using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Domain.Services;

/// <summary>Datos mínimos de un cuadernillo para evaluar sus alertas de seguimiento.</summary>
public sealed record TrackingAlertInput(
    BookletStatus Status,
    Submission? CurrentSubmission,
    bool HasFirstSubmission,
    bool HasCurrentReviewer,
    bool HasAcceptedAdvisor,
    DateOnly? SecondSubmissionDueDate,
    DateOnly? SecondSubmissionFirstOn,
    DateOnly? ThirdSubmissionDueDate,
    DateOnly? ThirdSubmissionFirstOn
);

/// <summary>
/// Evalúa las alertas operativas de un cuadernillo activo reutilizando <see cref="Submission.IsReviewOverdue"/>
/// y <see cref="KeyDateProgress"/>.
/// </summary>
public static class TrackingAlertEvaluator
{
    public static IReadOnlyList<TrackingAlert> Evaluate(
        Booklet booklet,
        DateOnly today,
        int reviewDays,
        int dueSoonDays
    )
    {
        ArgumentNullException.ThrowIfNull(booklet);

        var currentSubmission = booklet
            .Submissions.OrderByDescending(x => x.Number)
            .ThenByDescending(x => x.Version)
            .FirstOrDefault();

        return Evaluate(
            new TrackingAlertInput(
                booklet.Status,
                currentSubmission,
                HasFirstSubmission: booklet.Submissions.Any(x => x.Number == 1),
                HasCurrentReviewer: booklet.CurrentReviewAssignment is not null,
                HasAcceptedAdvisor: booklet.AcceptedAdvisorPersonId is not null,
                booklet.SecondSubmissionDueDate,
                booklet.FirstSubmittedOn(2),
                booklet.ThirdSubmissionDueDate,
                booklet.FirstSubmittedOn(3)
            ),
            today,
            reviewDays,
            dueSoonDays
        );
    }

    public static IReadOnlyList<TrackingAlert> Evaluate(
        TrackingAlertInput input,
        DateOnly today,
        int reviewDays,
        int dueSoonDays
    )
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.Status is BookletStatus.LevelConfirmed or BookletStatus.NotApproved)
            return [];

        var alerts = new List<TrackingAlert>(4);

        if (input.CurrentSubmission is { } current && current.IsReviewOverdue(today, reviewDays))
            alerts.Add(TrackingAlert.ReviewOverdue);

        if (
            IsSubmissionKeyDateOverdue(
                input.SecondSubmissionDueDate,
                input.SecondSubmissionFirstOn,
                today,
                dueSoonDays
            )
            || IsSubmissionKeyDateOverdue(
                input.ThirdSubmissionDueDate,
                input.ThirdSubmissionFirstOn,
                today,
                dueSoonDays
            )
        )
            alerts.Add(TrackingAlert.KeyDateOverdue);

        if (
            input.HasFirstSubmission
            && !input.HasCurrentReviewer
            && input.Status != BookletStatus.ThirdSubmissionApproved
        )
            alerts.Add(TrackingAlert.NoReviewer);

        if (!input.HasAcceptedAdvisor)
            alerts.Add(TrackingAlert.NoAdvisor);

        return alerts;
    }

    private static bool IsSubmissionKeyDateOverdue(
        DateOnly? dueDate,
        DateOnly? firstSubmittedOn,
        DateOnly today,
        int dueSoonDays
    ) =>
        dueDate is { } date
        && KeyDateProgress.ForSubmission(date, firstSubmittedOn, today, dueSoonDays).Status
            == KeyDateStatus.Overdue;
}
