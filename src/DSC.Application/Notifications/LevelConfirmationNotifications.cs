using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.Notifications;

public static class LevelConfirmationNotifications
{
    public static NotificationMessage ToLeader(Booklet booklet) =>
        new(
            NotificationTypes.LevelGranted,
            $"Se confirmó tu nivel {booklet.TrainingLevel.Code}. Tu cuadernillo quedó cerrado.",
            "/formacion/cuadernillo",
            $"booklet:{booklet.Id}:level-confirmed:leader"
        );

    public static NotificationMessage ToAdvisor(Booklet booklet) =>
        new(
            NotificationTypes.LevelGranted,
            $"Se confirmó el nivel {booklet.TrainingLevel.Code} de {booklet.Leader.FullName}. Su cuadernillo quedó cerrado.",
            "/formacion/asesorias",
            $"booklet:{booklet.Id}:level-confirmed:advisor"
        );
}
