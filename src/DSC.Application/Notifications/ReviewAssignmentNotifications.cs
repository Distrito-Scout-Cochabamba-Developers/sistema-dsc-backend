using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.Notifications;

public static class ReviewAssignmentNotifications
{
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
