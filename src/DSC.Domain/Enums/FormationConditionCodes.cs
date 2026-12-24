namespace DSC.Domain.Enums;

public static class FormationConditionCodes
{
    public const string Rover = "ROVER";
    public const string Leader = "LEADER";

    public static bool IsKnown(string? code) => code is Rover or Leader;
}
