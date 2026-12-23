namespace DSC.Domain.Enums;

public static class AdvisoryStatusCodes
{
    public const string Requested = "REQUESTED";
    public const string Accepted = "ACCEPTED";
    public const string Rejected = "REJECTED";
    public const string Terminated = "TERMINATED";

    public static string ToCode(this AdvisoryStatus status) =>
        status switch
        {
            AdvisoryStatus.Requested => Requested,
            AdvisoryStatus.Accepted => Accepted,
            AdvisoryStatus.Rejected => Rejected,
            AdvisoryStatus.Terminated => Terminated,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static AdvisoryStatus ToAdvisoryStatus(string code) =>
        code switch
        {
            Requested => AdvisoryStatus.Requested,
            Accepted => AdvisoryStatus.Accepted,
            Rejected => AdvisoryStatus.Rejected,
            Terminated => AdvisoryStatus.Terminated,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
        };
}
