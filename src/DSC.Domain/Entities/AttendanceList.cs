using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>
/// Lista de asistencia de una sesión: qué inscritos de la programación asistieron, quién la anotó y cuándo.
/// </summary>
public class AttendanceList
{
    public long Id { get; set; }
    public long TrainingModuleScheduleId { get; set; }

    /// <summary>Programación de la sesión; las claves compuestas impiden mezclarla con otra.</summary>
    public long TrainingModuleSessionId { get; init; }
    public long RecordedByUserId { get; set; }
    public DateTime RecordedAt { get; set; }

    // Navegación
    public TrainingModuleSchedule Schedule { get; set; } = null!;
    public User RecordedByUser { get; set; } = null!;
    public ICollection<AttendanceListEntry> Entries { get; set; } = [];

    /// <param name="schedule">Sesión con su programación (estado e inscripciones) cargada.</param>
    /// <param name="today">Fecha actual en Bolivia.</param>
    /// <param name="presence">Asistencia por inscripción; debe cubrir exactamente a los inscritos.</param>
    public static AttendanceList Record(
        TrainingModuleSchedule schedule,
        IReadOnlyCollection<(long EnrollmentId, bool Present)> presence,
        long recordedByUserId,
        DateTime recordedAtUtc,
        DateOnly today
    )
    {
        if (schedule.IsEffectivelyCancelled)
            throw new AttendanceSessionCancelledException();
        if (schedule.SessionDate > today)
            throw new AttendanceSessionNotStartedException();

        var enrolled = schedule.Session.Enrollments.Select(e => e.Id).ToHashSet();
        var given = presence.Select(p => p.EnrollmentId).ToList();
        if (given.Count != given.Distinct().Count())
            throw new InvalidAttendanceEntriesException(
                "Hay inscripciones repetidas en la lista de asistencia."
            );
        if (!enrolled.SetEquals(given))
            throw new InvalidAttendanceEntriesException(
                "La lista de asistencia debe incluir a todos los inscritos de la programación y solo a ellos."
            );

        return new AttendanceList
        {
            TrainingModuleScheduleId = schedule.Id,
            TrainingModuleSessionId = schedule.TrainingModuleSessionId,
            Schedule = schedule,
            RecordedByUserId = recordedByUserId,
            RecordedAt = recordedAtUtc,
            Entries = presence
                .Select(p => new AttendanceListEntry
                {
                    TrainingModuleSessionId = schedule.TrainingModuleSessionId,
                    TrainingModuleEnrollmentId = p.EnrollmentId,
                    Present = p.Present,
                })
                .ToList(),
        };
    }
}
