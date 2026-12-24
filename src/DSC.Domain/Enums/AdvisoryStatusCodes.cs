namespace DSC.Domain.Enums;

public static class AdvisoryStatusCodes
{
    public const string Requested = "REQUESTED";
    public const string Accepted = "ACCEPTED";
    public const string Rejected = "REJECTED";
    public const string Terminated = "TERMINATED";
    public const string Cancelled = "CANCELLED";

    public static string ToCode(this AdvisoryStatus status) =>
        status switch
        {
            AdvisoryStatus.Requested => Requested,
            AdvisoryStatus.Accepted => Accepted,
            AdvisoryStatus.Rejected => Rejected,
            AdvisoryStatus.Terminated => Terminated,
            AdvisoryStatus.Cancelled => Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static AdvisoryStatus ToAdvisoryStatus(string code) =>
        code switch
        {
            Requested => AdvisoryStatus.Requested,
            Accepted => AdvisoryStatus.Accepted,
            Rejected => AdvisoryStatus.Rejected,
            Terminated => AdvisoryStatus.Terminated,
            Cancelled => AdvisoryStatus.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
        };
}
