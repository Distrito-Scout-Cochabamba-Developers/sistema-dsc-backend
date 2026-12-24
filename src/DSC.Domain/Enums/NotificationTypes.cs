namespace DSC.Domain.Enums;

public static class NotificationTypes
{
    public const string AdvisoryRequested = "ADVISORY_REQUESTED";
    public const string AdvisoryAccepted = "ADVISORY_ACCEPTED";
    public const string AdvisoryRejected = "ADVISORY_REJECTED";
    public const string AdvisoryTerminated = "ADVISORY_TERMINATED";
    public const string AdvisoryCancelled = "ADVISORY_CANCELLED";
    public const string CommissionInvitation = "COMMISSION_INVITATION";
    public const string ReviewAssigned = "REVIEW_ASSIGNED";
    public const string ReviewerReplaced = "REVIEWER_REPLACED";
    public const string BookletNotApproved = "BOOKLET_NOT_APPROVED";
    public const string SubmissionMade = "SUBMISSION_MADE";
    public const string ReviewFinished = "REVIEW_FINISHED";
    public const string ReviewOverdue = "REVIEW_OVERDUE";
    public const string KeyDateDueSoon = "KEY_DATE_DUE_SOON";
    public const string KeyDateOverdue = "KEY_DATE_OVERDUE";
    public const string NoReviewerAvailable = "NO_REVIEWER_AVAILABLE";
    public const string BranchUpdateRequested = "BRANCH_UPDATE_REQUESTED";
    public const string LevelGranted = "LEVEL_GRANTED";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        AdvisoryRequested,
        AdvisoryAccepted,
        AdvisoryRejected,
        AdvisoryTerminated,
        AdvisoryCancelled,
        CommissionInvitation,
        ReviewAssigned,
        ReviewerReplaced,
        BookletNotApproved,
        SubmissionMade,
        ReviewFinished,
        ReviewOverdue,
        KeyDateDueSoon,
        KeyDateOverdue,
        NoReviewerAvailable,
        BranchUpdateRequested,
        LevelGranted,
    };
}
