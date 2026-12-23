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
            $"/formacion/cuadernillo/{booklet.Id}/envios?envio={submission.Id}",
            $"submission:{submission.Id}:made"
        );

    /// <summary>Para el revisor vigente: hay un envío que revisar.</summary>
    public static NotificationMessage ReadyForReview(Booklet booklet, Submission submission) =>
        new(
            NotificationTypes.SubmissionMade,
            $"Tienes para revisar el {OrdinalOf(submission.Number)} envío del cuadernillo {booklet.TrainingLevel.Code} de {booklet.Leader.FullName}.",
            $"/formacion/revisiones/{submission.Id}",
            $"submission:{submission.Id}:ready-for-review"
        );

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
