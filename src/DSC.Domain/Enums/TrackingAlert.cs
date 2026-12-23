namespace DSC.Domain.Enums;

/// <summary>Alertas operativas mostradas en el panel de seguimiento para cuadernillos activos.</summary>
public enum TrackingAlert
{
    ReviewOverdue = 1,
    KeyDateOverdue = 2,
    NoReviewer = 3,
    NoAdvisor = 4,
}

public static class TrackingAlertCodes
{
    public const string ReviewOverdue = "REVIEW_OVERDUE";
    public const string KeyDateOverdue = "KEY_DATE_OVERDUE";
    public const string NoReviewer = "NO_REVIEWER";
    public const string NoAdvisor = "NO_ADVISOR";

    public static string ToCode(this TrackingAlert alert) =>
        alert switch
        {
            TrackingAlert.ReviewOverdue => ReviewOverdue,
            TrackingAlert.KeyDateOverdue => KeyDateOverdue,
            TrackingAlert.NoReviewer => NoReviewer,
            TrackingAlert.NoAdvisor => NoAdvisor,
            _ => throw new ArgumentOutOfRangeException(nameof(alert), alert, null),
        };

    public static bool TryParse(string code, out TrackingAlert alert)
    {
        switch (code)
        {
            case ReviewOverdue:
                alert = TrackingAlert.ReviewOverdue;
                return true;
            case KeyDateOverdue:
                alert = TrackingAlert.KeyDateOverdue;
                return true;
            case NoReviewer:
                alert = TrackingAlert.NoReviewer;
                return true;
            case NoAdvisor:
                alert = TrackingAlert.NoAdvisor;
                return true;
            default:
                alert = default;
                return false;
        }
    }
}
