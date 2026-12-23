namespace DSC.Domain.Enums;

public enum BookletStartBlockedReason
{
    LevelCompleted = 1,
    ThirdSubmissionRequired = 2,
    BookletActive = 3,
}

public static class BookletStartBlockedReasonCodes
{
    public const string LevelCompleted = "LEVEL_COMPLETED";
    public const string ThirdSubmissionRequired = "THIRD_SUBMISSION_REQUIRED";
    public const string BookletActive = "BOOKLET_ACTIVE";

    public static string ToCode(this BookletStartBlockedReason reason) =>
        reason switch
        {
            BookletStartBlockedReason.LevelCompleted => LevelCompleted,
            BookletStartBlockedReason.ThirdSubmissionRequired => ThirdSubmissionRequired,
            BookletStartBlockedReason.BookletActive => BookletActive,
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
        };
}
