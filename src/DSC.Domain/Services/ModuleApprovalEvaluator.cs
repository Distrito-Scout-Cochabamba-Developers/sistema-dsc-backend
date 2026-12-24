using DSC.Domain.Entities;

namespace DSC.Domain.Services;

public readonly record struct SessionAttendance(
    DateOnly SessionDate,
    bool Cancelled,
    bool? Present
);

public sealed record ModuleApprovalResult(bool Approved, DateOnly? ApprovalDate);

public static class ModuleApprovalEvaluator
{
    /// <summary>
    /// Resultado por inscripción. Queda vacío mientras la última sesión no cancelada no tenga su lista
    /// anotada, o si la programación está cancelada. Exige las sesiones con sus listas y las inscripciones
    /// cargadas.
    /// </summary>
    public static IReadOnlyDictionary<long, ModuleApprovalResult> EvaluateProgramming(
        TrainingModuleSession programming
    )
    {
        var last = programming
            .Schedules.Where(schedule => !schedule.IsCancelled)
            .OrderBy(schedule => schedule.SessionDate)
            .ThenBy(schedule => schedule.EndTime)
            .ThenBy(schedule => schedule.Id)
            .LastOrDefault();
        if (programming.IsCancelled || last?.AttendanceList is null)
            return new Dictionary<long, ModuleApprovalResult>();

        return programming.Enrollments.ToDictionary(
            enrollment => enrollment.Id,
            enrollment =>
                Evaluate(
                    programming.Schedules.Select(schedule => new SessionAttendance(
                        schedule.SessionDate,
                        schedule.IsCancelled,
                        schedule
                            .AttendanceList?.Entries.FirstOrDefault(entry =>
                                entry.TrainingModuleEnrollmentId == enrollment.Id
                            )
                            ?.Present
                    ))
                )!
        );
    }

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
