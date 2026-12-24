using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.Notifications;

/// <summary>
/// Avisos de un vínculo de asesoría. Cada cambio ocurre una sola vez por vínculo y cada nueva solicitud es otro
/// vínculo, así que su identificador basta para distinguir los eventos.
/// </summary>
public static class AdvisoryNotifications
{
    private const string LeaderLink = "/formacion/cuadernillo";
    private const string AdvisorLink = "/formacion/asesorias";

    public static NotificationMessage Requested(Advisory advisory) =>
        new(
            NotificationTypes.AdvisoryRequested,
            $"{advisory.Booklet.Leader.FullName} te solicitó como Asesor Personal de Formación para su cuadernillo {LevelOf(advisory)}.",
            $"{AdvisorLink}?solicitud={advisory.Id}",
            $"advisory:{advisory.Id}:requested"
        );

    public static NotificationMessage Accepted(Advisory advisory) =>
        new(
            NotificationTypes.AdvisoryAccepted,
            $"{advisory.Advisor.FullName} aceptó ser Asesor Personal de Formación de tu cuadernillo {LevelOf(advisory)}.",
            LeaderLink,
            $"advisory:{advisory.Id}:accepted"
        );

    public static NotificationMessage Rejected(Advisory advisory) =>
        new(
            NotificationTypes.AdvisoryRejected,
            $"{advisory.Advisor.FullName} rechazó la solicitud de asesoría de tu cuadernillo {LevelOf(advisory)}. Puedes elegir otro Asesor Personal de Formación.",
            LeaderLink,
            $"advisory:{advisory.Id}:rejected"
        );

    public static NotificationMessage Cancelled(Advisory advisory) =>
        new(
            NotificationTypes.AdvisoryCancelled,
            $"Se canceló la solicitud de asesoría de tu cuadernillo {LevelOf(advisory)}: {advisory.Advisor.FullName} ya no puede ser Asesor Personal de Formación. Puedes elegir otro.",
            LeaderLink,
            $"advisory:{advisory.Id}:cancelled"
        );

    public static NotificationMessage TerminatedByLeader(Advisory advisory) =>
        new(
            NotificationTypes.AdvisoryTerminated,
            $"{advisory.Booklet.Leader.FullName} terminó el vínculo de asesoría de su cuadernillo {LevelOf(advisory)}.",
            AdvisorLink,
            $"advisory:{advisory.Id}:terminated"
        );

    public static NotificationMessage TerminatedByAdvisor(Advisory advisory) =>
        new(
            NotificationTypes.AdvisoryTerminated,
            $"{advisory.Advisor.FullName} terminó el vínculo de asesoría de tu cuadernillo {LevelOf(advisory)}. Debes elegir otro Asesor Personal de Formación.",
            LeaderLink,
            $"advisory:{advisory.Id}:terminated"
        );

    private static string LevelOf(Advisory advisory) => advisory.Booklet.TrainingLevel.Code;
}
