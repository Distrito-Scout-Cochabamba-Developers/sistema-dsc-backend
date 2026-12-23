namespace DSC.Domain.Enums;

public enum KeyDateStatus
{
    Upcoming = 1,
    DueSoon = 2,
    Overdue = 3,
    Met = 4,
}

public static class KeyDateStatusCodes
{
    public static string ToCode(this KeyDateStatus status) =>
        status switch
        {
            KeyDateStatus.Upcoming => "UPCOMING",
            KeyDateStatus.DueSoon => "DUE_SOON",
            KeyDateStatus.Overdue => "OVERDUE",
            KeyDateStatus.Met => "MET",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
}
