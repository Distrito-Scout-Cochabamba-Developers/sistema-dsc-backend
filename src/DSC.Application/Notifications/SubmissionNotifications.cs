using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.Notifications;

public static class SubmissionNotifications
{
    private const string BranchHistoryLink = "/perfil/historial";

    public static NotificationMessage Made(
        Booklet booklet,
        Submission submission,
        Person advisor
    ) =>
        new(
            NotificationTypes.SubmissionMade,
            $"{advisor.FullName} hizo el {OrdinalOf(submission.Number)} envío de tu cuadernillo {booklet.TrainingLevel.Code}.",
            SubmissionLink(booklet, submission),
            $"submission:{submission.Id}:made"
        );

    /// <summary>Para el revisor vigente: hay un envío que revisar.</summary>
    public static NotificationMessage ReadyForReview(Booklet booklet, Submission submission) =>
        new(
            NotificationTypes.SubmissionMade,
            $"Tienes para revisar el {OrdinalOf(submission.Number)} envío del cuadernillo {booklet.TrainingLevel.Code} de {booklet.Leader.FullName}.",
            ReviewLink(submission),
            $"submission:{submission.Id}:ready-for-review"
        );

    public static NotificationMessage ReviewFinishedToLeader(
        Booklet booklet,
        Submission submission
    ) => ReviewFinished(booklet, submission, $"de tu cuadernillo {booklet.TrainingLevel.Code}");

    public static NotificationMessage ReviewFinishedToAdvisor(
        Booklet booklet,
        Submission submission
    ) => ReviewFinished(booklet, submission, OfBooklet(booklet));

    /// <summary>
    /// Para el revisor vigente, una sola vez por envío y versión. Su clave no es la de los Responsables: uno ya
    /// avisado puede pasar a ser el revisor.
    /// </summary>
    public static NotificationMessage ReviewOverdueToReviewer(
        Booklet booklet,
        Submission submission,
        int reviewDays
    ) =>
        new(
            NotificationTypes.ReviewOverdue,
            $"Pasaron más de {reviewDays} días y falta terminar tu revisión del {OrdinalOf(submission.Number)} envío {OfBooklet(booklet)}.",
            ReviewLink(submission),
            $"submission:{submission.Id}:review-overdue:reviewer"
        );

    /// <summary>Para los Responsables de Formación Distrital, haya o no revisor.</summary>
    public static NotificationMessage ReviewOverdueToManagers(
        Booklet booklet,
        Submission submission,
        int reviewDays
    )
    {
        var reviewer = booklet.CurrentReviewAssignment is { } assignment
            ? $"Su revisor es {assignment.Reviewer.FullName}."
            : "No tiene revisor.";
        return new(
            NotificationTypes.ReviewOverdue,
            $"Pasaron más de {reviewDays} días y falta terminar la revisión del {OrdinalOf(submission.Number)} envío {OfBooklet(booklet)}. {reviewer}",
            SubmissionLink(booklet, submission),
            $"submission:{submission.Id}:review-overdue:managers"
        );
    }

    private static NotificationMessage ReviewFinished(
        Booklet booklet,
        Submission submission,
        string ofBooklet
    ) =>
        new(
            NotificationTypes.ReviewFinished,
            $"Terminó la revisión del {OrdinalOf(submission.Number)} envío {ofBooklet}: {(submission.Status == SubmissionStatus.Approved ? "aprobado" : "observado")}.",
            SubmissionLink(booklet, submission),
            $"submission:{submission.Id}:review-finished"
        );

    private static string OfBooklet(Booklet booklet) =>
        $"del cuadernillo {booklet.TrainingLevel.Code} de {booklet.Leader.FullName}";

    private static string SubmissionLink(Booklet booklet, Submission submission) =>
        $"/formacion/cuadernillo/{booklet.Id}/envios?envio={submission.Id}";

    private static string ReviewLink(Submission submission) =>
        $"/formacion/revisiones/{submission.Id}";

    /// <summary>Cada rechazo de una rama distinta es otro evento, por eso la clave lleva su hora.</summary>
    public static NotificationMessage BranchUpdateRequested(
        Booklet booklet,
        Person advisor,
        string branchName
    ) =>
        new(
            NotificationTypes.BranchUpdateRequested,
            $"{advisor.FullName} indicó que {branchName} no es la rama correcta para tu cuadernillo {booklet.TrainingLevel.Code}. Actualiza tu rama actual para que pueda hacer el primer envío.",
            BranchHistoryLink,
            $"booklet:{booklet.Id}:branch-rejected:{booklet.BranchRejectedAt:O}"
        );

    private static string OrdinalOf(int number) =>
        number switch
        {
            1 => "primer",
            2 => "segundo",
            _ => "tercer",
        };
}
