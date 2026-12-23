namespace DSC.Domain.Enums;

public static class BookletStatusCodes
{
    public const string AwaitingAdvisor = "AWAITING_ADVISOR";
    public const string InProgress = "IN_PROGRESS";
    public const string ThirdSubmissionApproved = "THIRD_SUBMISSION_APPROVED";
    public const string LevelConfirmed = "LEVEL_CONFIRMED";
    public const string NotApproved = "NOT_APPROVED";

    public static string ToCode(this BookletStatus status) =>
        status switch
        {
            BookletStatus.AwaitingAdvisor => AwaitingAdvisor,
            BookletStatus.InProgress => InProgress,
            BookletStatus.ThirdSubmissionApproved => ThirdSubmissionApproved,
            BookletStatus.LevelConfirmed => LevelConfirmed,
            BookletStatus.NotApproved => NotApproved,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static BookletStatus ToBookletStatus(string code) =>
        code switch
        {
            AwaitingAdvisor => BookletStatus.AwaitingAdvisor,
            InProgress => BookletStatus.InProgress,
            ThirdSubmissionApproved => BookletStatus.ThirdSubmissionApproved,
            LevelConfirmed => BookletStatus.LevelConfirmed,
            NotApproved => BookletStatus.NotApproved,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
        };
}
