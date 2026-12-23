namespace DSC.Domain.Enums;

public enum SubmissionStatus
{
    UnderReview = 1,
    Observed = 2,
    Approved = 3,
}

public static class SubmissionStatusCodes
{
    public const string UnderReview = "UNDER_REVIEW";
    public const string Observed = "OBSERVED";
    public const string Approved = "APPROVED";

    public static string ToCode(this SubmissionStatus status) =>
        status switch
        {
            SubmissionStatus.UnderReview => UnderReview,
            SubmissionStatus.Observed => Observed,
            SubmissionStatus.Approved => Approved,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static SubmissionStatus ToSubmissionStatus(string code) =>
        code switch
        {
            UnderReview => SubmissionStatus.UnderReview,
            Observed => SubmissionStatus.Observed,
            Approved => SubmissionStatus.Approved,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
        };
}
