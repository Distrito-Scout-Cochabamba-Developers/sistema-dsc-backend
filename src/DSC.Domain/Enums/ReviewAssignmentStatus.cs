namespace DSC.Domain.Enums;

public enum ReviewAssignmentStatus
{
    Pending = 1,
    Accepted = 2,
    Rejected = 3,
    Replaced = 4,
}

public static class ReviewAssignmentStatusCodes
{
    public const string Pending = "PENDING";
    public const string Accepted = "ACCEPTED";
    public const string Rejected = "REJECTED";
    public const string Replaced = "REPLACED";

    public static string ToCode(this ReviewAssignmentStatus status) =>
        status switch
        {
            ReviewAssignmentStatus.Pending => Pending,
            ReviewAssignmentStatus.Accepted => Accepted,
            ReviewAssignmentStatus.Rejected => Rejected,
            ReviewAssignmentStatus.Replaced => Replaced,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static ReviewAssignmentStatus ToReviewAssignmentStatus(string code) =>
        code switch
        {
            Pending => ReviewAssignmentStatus.Pending,
            Accepted => ReviewAssignmentStatus.Accepted,
            Rejected => ReviewAssignmentStatus.Rejected,
            Replaced => ReviewAssignmentStatus.Replaced,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
        };
}
