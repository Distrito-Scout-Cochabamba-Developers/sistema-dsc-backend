using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>
/// Programación o dictado concreto de un módulo de formación en el distrito.
/// </summary>
public class TrainingModuleSession
{
    public long Id { get; set; }
    public long TrainingModuleId { get; set; }
    public short TrainingModuleSessionStatusId { get; set; }
    public bool IsRegistrationOpen { get; set; } = true;
    public int? Capacity { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navegación
    public TrainingModule TrainingModule { get; set; } = null!;
    public TrainingModuleSessionStatus Status { get; set; } = null!;
    public TrainingModuleLessonPlan? LessonPlan { get; set; }
    public ICollection<TrainingModuleSessionStatusHistory> StatusHistories { get; set; } = [];
    public ICollection<TrainingModuleSchedule> Schedules { get; set; } = [];
    public ICollection<TrainingModuleEnrollment> Enrollments { get; set; } = [];

    public bool IsCancelled =>
        string.Equals(Status?.Code, "CANCELLED", StringComparison.OrdinalIgnoreCase);

    /// <summary>Desfase horario fijo de Cochabamba (<c>America/La_Paz</c>, UTC-04:00).</summary>
    public static readonly TimeSpan BoliviaOffset = TimeSpan.FromHours(-4);

    internal static DateTimeOffset InBolivia(DateOnly date, TimeOnly time) =>
        new(date.ToDateTime(time), BoliviaOffset);

    public static void EnsureCapacityNotNegative(int? capacity)
    {
        if (capacity < 0)
            throw new RequestValidationException("El cupo no puede ser negativo.");
    }

    /// <summary>
    /// Instante de finalización de la última sesión no cancelada según los horarios registrados en
    /// <c>-04:00</c>; null si no queda ninguna.
    /// </summary>
    public DateTimeOffset? GetLastScheduleEndsAt() =>
        Schedules
            .Where(block => !block.IsCancelled)
            .Select(block => (DateTimeOffset?)block.EndsAt)
            .Max();

    /// <summary>
    /// Instante de inicio de la primera sesión no cancelada en <c>-04:00</c>; null si no queda ninguna.
    /// </summary>
    public DateTimeOffset? GetFirstScheduleStartsAt() =>
        Schedules
            .Where(block => !block.IsCancelled)
            .Select(block => (DateTimeOffset?)block.StartsAt)
            .Min();

    /// <summary>
    /// Por qué la programación no admite inscripciones en <paramref name="utcNow"/>, o null si las admite.
    /// Criterio único del calendario y de la inscripción; exige <see cref="Schedules"/> con su lista de
    /// asistencia y <see cref="Enrollments"/> cargados.
    /// </summary>
    public EnrollmentBlock? GetEnrollmentBlock(DateTimeOffset utcNow)
    {
        if (GetEndBlock(utcNow) is { } ended)
            return ended;
        if (!IsRegistrationOpen)
            return EnrollmentBlock.RegistrationClosed;
        if (Schedules.Any(block => block.AttendanceList is not null))
            return EnrollmentBlock.AttendanceRecorded;
        if (Capacity is int capacity && Enrollments.Count >= capacity)
            return EnrollmentBlock.Full;
        return null;
    }

    /// <summary>
    /// Por qué ya no se puede cancelar una inscripción en <paramref name="utcNow"/>, o null si se puede.
    /// Criterio único del calendario y de la cancelación; exige <see cref="Schedules"/> con su lista de
    /// asistencia cargada.
    /// </summary>
    public EnrollmentBlock? GetEnrollmentCancellationBlock(DateTimeOffset utcNow)
    {
        if (GetEndBlock(utcNow) is { } ended)
            return ended;
        if (Schedules.Any(block => block.AttendanceList is not null))
            return EnrollmentBlock.AttendanceRecorded;
        if (utcNow >= GetFirstScheduleStartsAt())
            return EnrollmentBlock.Started;
        return null;
    }

    private EnrollmentBlock? GetEndBlock(DateTimeOffset utcNow)
    {
        if (IsCancelled)
            return EnrollmentBlock.Cancelled;
        if (string.Equals(Status?.Code, "CLOSED", StringComparison.OrdinalIgnoreCase))
            return EnrollmentBlock.Finished;
        if (GetLastScheduleEndsAt() is not { } endsAt)
            return EnrollmentBlock.Cancelled;
        return utcNow >= endsAt ? EnrollmentBlock.Finished : null;
    }

    /// <summary>
    /// Indica si la programación es inmutable en el instante <paramref name="utcNow"/>
    /// por estar cerrada, cancelada o haber alcanzado el fin de su última sesión.
    /// </summary>
    public bool IsImmutableAt(DateTimeOffset utcNow)
    {
        var status = Status?.Code?.ToUpperInvariant();
        if (status is "CANCELLED" or "CLOSED")
            return true;

        var endsAt = GetLastScheduleEndsAt();
        return endsAt.HasValue && utcNow >= endsAt.Value;
    }

    /// <summary>
    /// Indica si la programación aún puede editarse en el instante <paramref name="utcNow"/>.
    /// </summary>
    public bool CanEditAt(DateTimeOffset utcNow) => !IsImmutableAt(utcNow);

    public sealed record InstructorAssignmentSpec(
        InstructorType Type,
        long? PersonId,
        long? UserId,
        string? ExternalName,
        string? ExternalPhone,
        string? ExternalInstitution
    );

    private void EnsureMutableAt(DateTimeOffset utcNow, string action, string cancelledMessage)
    {
        var status = Status?.Code?.ToUpperInvariant();
        if (status is "CANCELLED")
            throw new InvalidOperationException(cancelledMessage);

        if (status is "CLOSED")
            throw new InvalidOperationException($"No se puede {action} una programación cerrada.");

        var endsAt = GetLastScheduleEndsAt();
        if (endsAt.HasValue && utcNow >= endsAt.Value)
            throw new InvalidOperationException(
                $"No se puede {action} una programación que ya finalizó."
            );
    }

    /// <summary>
    /// Valida que la programación no esté cerrada, cancelada ni finalizada; de lo contrario
    /// lanza <see cref="InvalidOperationException"/> (mapeada a 409 Conflict).
    /// </summary>
    public void EnsureCanEdit(DateTimeOffset utcNow) =>
        EnsureMutableAt(utcNow, "modificar", "No se puede modificar una programación cancelada.");

    /// <summary>
    /// Valida que la programación siga vigente, no esté cerrada ni cancelada y no tenga asistencia anotada;
    /// de lo contrario lanza <see cref="InvalidOperationException"/> (mapeada a 409 Conflict). Exige la lista
    /// de asistencia de las sesiones cargada.
    /// </summary>
    public void EnsureCanCancel(DateTimeOffset utcNow)
    {
        EnsureMutableAt(utcNow, "cancelar", "La programación ya fue cancelada.");
        // Como en una sola sesión: la lista anotada prueba que se realizó.
        if (Schedules.Any(schedule => schedule.AttendanceList is not null))
            throw new InvalidOperationException(
                "No se puede cancelar una programación con asistencia anotada."
            );
    }

    /// <summary>
    /// Admite las sesiones, los lugares y el cupo máximo de una edición; no cambia nada hasta
    /// <see cref="ProgrammingEdit.Apply"/>. Exige las sesiones con su disertante, evaluaciones y lista de
    /// asistencia, y las inscripciones cargadas.
    /// </summary>
    /// <param name="facilities">Lugares registrados entre los solicitados, por id.</param>
    public ProgrammingEdit PlanEdit(
        ProgrammingEditRequest request,
        IReadOnlyDictionary<long, Facility> facilities,
        DateTimeOffset utcNow
    ) => new(this, request, facilities, utcNow);

    /// <summary>Solo para <see cref="ProgrammingEdit.Apply"/>, que antes admite la edición completa.</summary>
    internal void ApplyEdit(
        ProgrammingEditRequest request,
        IEnumerable<TrainingModuleSchedule> removed,
        IEnumerable<(
            ScheduleDetails Details,
            TrainingModuleSchedule? Existing,
            InstructorAssignmentSpec Instructor
        )> blocks,
        DateTimeOffset utcNow
    )
    {
        if (request.HasCapacity)
            Capacity = request.Capacity;
        IsRegistrationOpen = request.IsRegistrationOpen ?? IsRegistrationOpen;
        foreach (var schedule in removed)
            Schedules.Remove(schedule);
        foreach (var (details, existing, instructor) in blocks)
        {
            if (existing is null)
                AddSchedule(details, instructor, utcNow);
            else
                existing.Apply(details, instructor, utcNow);
        }
    }

    public void AddSchedule(
        ScheduleDetails details,
        InstructorAssignmentSpec instructor,
        DateTimeOffset utcNow
    )
    {
        var schedule = new TrainingModuleSchedule { TrainingModuleSessionId = Id };
        schedule.Apply(details, instructor, utcNow);
        Schedules.Add(schedule);
    }

    /// <summary>
    /// Cancela una sola sesión; las demás y su asistencia no cambian. Exige la lista de asistencia de las
    /// sesiones cargada.
    /// </summary>
    /// <exception cref="KeyNotFoundException">La sesión no es de esta programación.</exception>
    public void CancelSchedule(
        long scheduleId,
        DateTimeOffset utcNow,
        long cancelledByUserId,
        string? reason
    )
    {
        var schedule =
            Schedules.FirstOrDefault(item => item.Id == scheduleId)
            ?? throw new KeyNotFoundException(
                $"No se encontró la sesión '{scheduleId}' en la programación."
            );
        EnsureCanEdit(utcNow);
        schedule.Cancel(utcNow, cancelledByUserId, reason);
    }

    /// <summary>
    /// Cancela la programación antes de la finalización de su última sesión, cierra las inscripciones
    /// y registra la transición en <see cref="StatusHistories"/>.
    /// </summary>
    public TrainingModuleSessionStatusHistory Cancel(
        DateTimeOffset utcNow,
        TrainingModuleSessionStatus cancelledStatus,
        long? changedByUserId,
        string? reason = null
    )
    {
        ArgumentNullException.ThrowIfNull(cancelledStatus);
        EnsureCanCancel(utcNow);

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (normalizedReason is { Length: > 255 })
            normalizedReason = normalizedReason[..255];

        TrainingModuleSessionStatusId = cancelledStatus.Id;
        Status = cancelledStatus;
        IsRegistrationOpen = false;

        var history = new TrainingModuleSessionStatusHistory
        {
            TrainingModuleSessionId = Id,
            StatusId = cancelledStatus.Id,
            ChangedByUserId = changedByUserId,
            Reason = normalizedReason,
            ChangedAt = utcNow.UtcDateTime,
        };
        StatusHistories.Add(history);
        return history;
    }

    /// <summary>
    /// Indica si la persona es disertante interna de alguna sesión no cancelada. Exige
    /// <see cref="Schedules"/> con su disertante cargado.
    /// </summary>
    public bool IsTaughtBy(long personId) =>
        Schedules.Any(block =>
            !block.IsCancelled
            && block.Instructor is { InstructorType: InstructorType.Internal } instructor
            && instructor.PersonId == personId
        );

    /// <summary>
    /// Valida la inscripción de una persona; quien dicta una sesión no participa como inscrito. Debe invocarse sobre una lectura bloqueada; un duplicado se evalúa
    /// antes que el cupo para que no consuma una plaza.
    /// </summary>
    public void EnsureCanEnroll(long personId, DateTimeOffset utcNow)
    {
        var block = GetEnrollmentBlock(utcNow);
        if (
            block is null or EnrollmentBlock.Full
            && Enrollments.Any(enrollment => enrollment.PersonId == personId)
        )
            throw new AlreadyEnrolledException();

        if (block is null or EnrollmentBlock.Full && IsTaughtBy(personId))
            throw new InstructorCannotEnrollException();

        if (block is null)
            return;

        throw block switch
        {
            EnrollmentBlock.Cancelled => new SessionCancelledException(),
            EnrollmentBlock.Finished => new SessionFinishedException(),
            EnrollmentBlock.RegistrationClosed => new EnrollmentClosedException(),
            EnrollmentBlock.AttendanceRecorded => new EnrollmentAttendanceRecordedException(),
            EnrollmentBlock.Full => new SessionFullException(),
            _ => new ArgumentOutOfRangeException(nameof(block), block, null),
        };
    }

    /// <summary>
    /// Valida que la persona pueda cancelar su inscripción y la devuelve. Debe invocarse sobre una lectura bloqueada.
    /// </summary>
    /// <exception cref="KeyNotFoundException">La persona no está inscrita.</exception>
    public TrainingModuleEnrollment EnsureCanCancelEnrollment(long personId, DateTimeOffset utcNow)
    {
        var enrollment =
            Enrollments.FirstOrDefault(item => item.PersonId == personId)
            ?? throw new KeyNotFoundException("No estás inscrito en esta programación.");

        return GetEnrollmentCancellationBlock(utcNow) switch
        {
            null => enrollment,
            EnrollmentBlock.Cancelled => throw new SessionCancelledException(),
            EnrollmentBlock.Finished => throw new SessionFinishedException(),
            EnrollmentBlock.AttendanceRecorded =>
                throw new EnrollmentCancellationAttendanceRecordedException(),
            EnrollmentBlock.Started => throw new EnrollmentCancellationAfterStartException(),
            var block => throw new ArgumentOutOfRangeException(nameof(utcNow), block, null),
        };
    }
}
