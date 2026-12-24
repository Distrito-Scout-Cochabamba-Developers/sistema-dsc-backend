namespace DSC.Domain.Enums;

/// <summary>Lo que el dirigente debe resolver para que su asesor pueda hacer el siguiente envío.</summary>
public enum SubmissionBlocker
{
    BranchMissing = 1,
    BranchUpdatePending = 2,
}

public static class SubmissionBlockerCodes
{
    public static string ToCode(this SubmissionBlocker blocker) =>
        blocker switch
        {
            SubmissionBlocker.BranchMissing => "BRANCH_MISSING",
            SubmissionBlocker.BranchUpdatePending => "BRANCH_UPDATE_PENDING",
            _ => throw new ArgumentOutOfRangeException(nameof(blocker), blocker, null),
        };
}
