using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.Notifications;

public static class ReviewAssignmentNotifications
{
    public static NotificationMessage Replaced(Booklet booklet, long assignmentId) =>
        new(
            NotificationTypes.ReviewerReplaced,
            $"Ya no revisas el cuadernillo {booklet.TrainingLevel.Code} de {booklet.Leader.FullName}.",
            "/formacion/revisiones",
            $"review-assignment:{assignmentId}:replaced"
        );

    public static NotificationMessage NotApproved(Booklet booklet, bool advisor) =>
        new(
            NotificationTypes.BookletNotApproved,
            $"El cuadernillo {booklet.TrainingLevel.Code} de {booklet.Leader.FullName} se cerró como no aprobado.",
            advisor ? "/formacion/asesorias" : "/formacion/cuadernillo",
            $"booklet:{booklet.Id}:not-approved:{(advisor ? "advisor" : "leader")}"
        );

    /// <summary>Cada reasignación es otra asignación, así que su identificador distingue los eventos.</summary>
    public static NotificationMessage Assigned(Booklet booklet, long assignmentId) =>
        new(
            NotificationTypes.ReviewAssigned,
            $"Se te asignó la revisión del cuadernillo {booklet.TrainingLevel.Code} de {booklet.Leader.FullName}. Acepta o rechaza la asignación.",
            $"/formacion/revisiones?asignacion={assignmentId}",
            $"review-assignment:{assignmentId}:assigned"
        );

    /// <summary>La clave lleva la última asignación: quedarse otra vez sin candidatos es otro evento.</summary>
    public static NotificationMessage NoReviewerAvailable(Booklet booklet) =>
        new(
            NotificationTypes.NoReviewerAvailable,
            $"No hay revisores disponibles para el cuadernillo {booklet.TrainingLevel.Code} de {booklet.Leader.FullName}. Asigna un revisor a mano.",
            $"/formacion/cuadernillo/{booklet.Id}/envios",
            $"booklet:{booklet.Id}:no-reviewer:{booklet.ReviewAssignments.Select(x => x.Id).DefaultIfEmpty().Max()}"
        );
}
