namespace DSC.Domain.Services;

public readonly record struct SessionAttendance(
    DateOnly SessionDate,
    bool Cancelled,
    bool? Present
);

public sealed record ModuleApprovalResult(bool Approved, DateOnly? ApprovalDate);

public static class ModuleApprovalEvaluator
{
    public static ModuleApprovalResult? Evaluate(IEnumerable<SessionAttendance> sessions)
    {
        var active = sessions.Where(session => !session.Cancelled).ToArray();
        if (active.Length == 0)
            return null;

        var approved = active.All(session => session.Present == true);
        return new ModuleApprovalResult(
            approved,
            approved ? active.Max(session => session.SessionDate) : null
        );
    }
}
