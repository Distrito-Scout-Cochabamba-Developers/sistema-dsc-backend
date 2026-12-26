using DSC.Domain.Exceptions;
using DSC.Domain.ValueObjects;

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
    /// <param name="today">
    /// Fecha actual en Bolivia; la hora de inicio y el cierre los decide
    /// <see cref="TrainingModuleSchedule.GetAttendanceRecordingBlock"/>.
    /// </param>
    /// <param name="presence">Asistencia por inscripción; debe cubrir exactamente a los inscritos.</param>
    public static AttendanceList Record(
        TrainingModuleSchedule schedule,
        IReadOnlyCollection<EnrollmentPresence> presence,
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
        EnsureNoRepeatedEnrollments(presence);
        if (!enrolled.SetEquals(presence.Select(p => p.EnrollmentId)))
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
                .Select(p => new AttendanceListEntry(p.Present)
                {
                    TrainingModuleSessionId = schedule.TrainingModuleSessionId,
                    TrainingModuleEnrollmentId = p.EnrollmentId,
                })
                .ToList(),
        };
    }

    /// <summary>
    /// Corrige la asistencia de las entradas que cambian, ignora las demás y devuelve la constancia de cada
    /// cambio.
    /// </summary>
    /// <param name="presence">Asistencia por inscripción; puede cubrir solo a parte de la lista.</param>
    public IReadOnlyList<AttendanceCorrection> Correct(
        IReadOnlyCollection<EnrollmentPresence> presence,
        string? reason,
        long correctedByUserId,
        DateTime correctedAtUtc
    )
    {
        if (reason?.Length > AttendanceCorrection.ReasonMaxLength)
            throw new InvalidAttendanceEntriesException(
                $"El motivo no puede superar los {AttendanceCorrection.ReasonMaxLength} caracteres."
            );
        EnsureNoRepeatedEnrollments(presence);
        var entries = Entries.ToDictionary(entry => entry.TrainingModuleEnrollmentId);
        if (presence.Any(p => !entries.ContainsKey(p.EnrollmentId)))
            throw new InvalidAttendanceEntriesException("La inscripción no pertenece a la lista.");

        var corrections = new List<AttendanceCorrection>();
        foreach (var (enrollmentId, present) in presence)
        {
            var entry = entries[enrollmentId];
            if (entry.Present == present)
                continue;
            corrections.Add(
                new AttendanceCorrection
                {
                    AttendanceListEntryId = entry.Id,
                    AttendanceListEntry = entry,
                    PreviousPresent = entry.Present,
                    NewPresent = present,
                    CorrectedByUserId = correctedByUserId,
                    CorrectedAt = correctedAtUtc,
                    Reason = reason,
                }
            );
            entry.Correct(present);
        }
        return corrections.Count > 0 ? corrections : throw new NoAttendanceChangesException();
    }

    private static void EnsureNoRepeatedEnrollments(
        IReadOnlyCollection<EnrollmentPresence> presence
    )
    {
        if (presence.DistinctBy(p => p.EnrollmentId).Count() != presence.Count)
            throw new InvalidAttendanceEntriesException(
                "Hay inscripciones repetidas en la lista de asistencia."
            );
    }
}
