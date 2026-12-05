namespace DSC.Domain.Enums;

public static class TrainingOriginCodes
{
    public const string System = "SYSTEM";
    public const string ManualRegistration = "MANUAL_REGISTRATION";
    public const string LevelConfirmation = "LEVEL_CONFIRMATION";

    public static string ToCode(this TrainingLevelOrigin origin) =>
        origin switch
        {
            TrainingLevelOrigin.ManualRegistration => ManualRegistration,
            TrainingLevelOrigin.LevelConfirmation => LevelConfirmation,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, null),
        };

    public static TrainingLevelOrigin ToTrainingLevelOrigin(string code) =>
        code switch
        {
            ManualRegistration => TrainingLevelOrigin.ManualRegistration,
            LevelConfirmation => TrainingLevelOrigin.LevelConfirmation,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
        };
}
