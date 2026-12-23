namespace DSC.Domain.Enums;

public enum SubmissionFileKind
{
    Booklet = 1,
    ProgramCycle = 2,
    Attachment = 3,
}

public static class SubmissionFileKindCodes
{
    public const string Booklet = "BOOKLET";
    public const string ProgramCycle = "PROGRAM_CYCLE";
    public const string Attachment = "ATTACHMENT";

    public static string ToCode(this SubmissionFileKind kind) =>
        kind switch
        {
            SubmissionFileKind.Booklet => Booklet,
            SubmissionFileKind.ProgramCycle => ProgramCycle,
            SubmissionFileKind.Attachment => Attachment,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    public static SubmissionFileKind ToSubmissionFileKind(string code) =>
        code switch
        {
            Booklet => SubmissionFileKind.Booklet,
            ProgramCycle => SubmissionFileKind.ProgramCycle,
            Attachment => SubmissionFileKind.Attachment,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
        };
}
