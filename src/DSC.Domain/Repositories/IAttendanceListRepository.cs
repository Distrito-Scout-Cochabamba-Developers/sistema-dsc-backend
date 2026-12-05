using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface IAttendanceListRepository
{
    Task LockProgrammingForScheduleAsync(long scheduleId, CancellationToken cancellationToken);

    Task<TrainingModuleSchedule?> FindScheduleForAccessAsync(
        long scheduleId,
        CancellationToken cancellationToken
    );

    /// <summary>Sesión con módulo, estado, disertantes e inscritos (con su persona) de la programación.</summary>
    Task<TrainingModuleSchedule?> FindScheduleAsync(
        long scheduleId,
        CancellationToken cancellationToken
    );

    /// <summary>Lista con sus entradas y la persona de quien la anotó.</summary>
    Task<AttendanceList?> FindByScheduleAsync(long scheduleId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AttendanceCorrection>> ListCorrectionsAsync(
        long scheduleId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Sesiones con módulo, estado y disertantes; si <paramref name="instructorPersonId"/> tiene valor,
    /// solo las que imparte esa persona (incluye disertantes asignados a toda la programación).
    /// </summary>
    Task<IReadOnlyList<TrainingModuleSchedule>> ListSchedulesAsync(
        DateOnly? from,
        DateOnly? to,
        long? instructorPersonId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlySet<long>> ListRecordedScheduleIdsAsync(
        IReadOnlyCollection<long> scheduleIds,
        CancellationToken cancellationToken
    );

    void Add(AttendanceList list);

    Task CorrectAsync(
        long programmingId,
        long scheduleId,
        IReadOnlyList<(long EnrollmentId, bool Present)> entries,
        string? reason,
        long userId,
        DateTime correctedAt,
        CancellationToken cancellationToken
    );

    Task SaveAndRecalculateAsync(
        long programmingId,
        DateTime evaluatedAt,
        CancellationToken cancellationToken
    );

    Task RecalculateApprovalsAsync(
        long programmingId,
        DateTime evaluatedAt,
        CancellationToken cancellationToken
    );

    /// <exception cref="DSC.Domain.Exceptions.AttendanceAlreadyRecordedException">
    /// Otra anotación concurrente ya guardó la lista de la misma sesión.
    /// </exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
