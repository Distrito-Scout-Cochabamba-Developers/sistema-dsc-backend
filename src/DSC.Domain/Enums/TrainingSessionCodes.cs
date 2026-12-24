namespace DSC.Domain.Enums;

public enum TrainingSessionStatus
{
    Scheduled = 1,
    Cancelled = 2,
}

public static class TrainingSessionStatusCodes
{
    public const string Scheduled = "SCHEDULED";
    public const string Cancelled = "CANCELLED";

    public static string ToCode(this TrainingSessionStatus status) =>
        status switch
        {
            TrainingSessionStatus.Scheduled => Scheduled,
            TrainingSessionStatus.Cancelled => Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static TrainingSessionStatus ToTrainingSessionStatus(string code) =>
        code switch
        {
            Scheduled => TrainingSessionStatus.Scheduled,
            Cancelled => TrainingSessionStatus.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
        };
}

public enum SessionModality
{
    InPerson = 1,
    Virtual = 2,
}

public static class SessionModalityCodes
{
    public const string InPerson = "IN_PERSON";
    public const string Virtual = "VIRTUAL";

    public static string ToCode(this SessionModality modality) =>
        modality switch
        {
            SessionModality.InPerson => InPerson,
            SessionModality.Virtual => Virtual,
            _ => throw new ArgumentOutOfRangeException(nameof(modality), modality, null),
        };

    public static SessionModality ToSessionModality(string code) =>
        code switch
        {
            InPerson => SessionModality.InPerson,
            Virtual => SessionModality.Virtual,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
        };
}
