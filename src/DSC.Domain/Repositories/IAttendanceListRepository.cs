using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

public interface IAttendanceListRepository
{
    /// <summary>
    /// Bloquea la programación de la sesión hasta el fin de la transacción, igual que
    /// <see cref="ITrainingModuleSessionRepository.LockProgrammingAsync"/>.
    /// </summary>
    Task LockProgrammingForScheduleAsync(long scheduleId, CancellationToken cancellationToken);

    Task<TrainingModuleSchedule?> FindScheduleForAccessAsync(
        long scheduleId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Sesión con módulo, estado, disertante e inscritos (con su persona) y las demás sesiones de la programación.
    /// </summary>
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
    /// Sesiones con módulo, estado, disertante y las demás sesiones de su programación;
    /// si <paramref name="instructorPersonId"/> tiene valor,
    /// solo las que imparte esa persona (incluye disertantes asignados a toda la programación).
    /// </summary>
    Task<IReadOnlyList<TrainingModuleSchedule>> ListSchedulesAsync(
        DateOnly? from,
        DateOnly? to,
        long? instructorPersonId,
        CancellationToken cancellationToken
    );

    Task<bool> HasInstructedSchedulesAsync(
        long instructorPersonId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlySet<long>> ListRecordedScheduleIdsAsync(
        IReadOnlyCollection<long> scheduleIds,
        CancellationToken cancellationToken
    );

    void Add(AttendanceList list);

    /// <summary>Lista con sus entradas, para modificarla.</summary>
    Task<AttendanceList?> FindForCorrectionAsync(
        long scheduleId,
        CancellationToken cancellationToken
    );

    void AddCorrections(IEnumerable<AttendanceCorrection> corrections);

    /// <summary>Programación con estado, inscripciones y sesiones con sus listas, según lo ya guardado.</summary>
    Task<TrainingModuleSession?> FindProgrammingForEvaluationAsync(
        long programmingId,
        CancellationToken cancellationToken
    );

    /// <summary>Evaluaciones de los inscritos de la programación, para modificarlas.</summary>
    Task<IReadOnlyList<ModuleApproval>> ListApprovalsAsync(
        long programmingId,
        CancellationToken cancellationToken
    );

    void AddApproval(ModuleApproval approval);

    /// <exception cref="DSC.Domain.Exceptions.AttendanceAlreadyRecordedException">
    /// Otra anotación concurrente ya guardó la lista de la misma sesión.
    /// </exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
