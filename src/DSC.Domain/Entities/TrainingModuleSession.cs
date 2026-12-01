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
    public Guid QrToken { get; set; } = Guid.NewGuid();
    public bool IsRegistrationOpen { get; set; } = true;
    public int? Capacity { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navegación
    public TrainingModule TrainingModule { get; set; } = null!;
    public TrainingModuleSessionStatus Status { get; set; } = null!;
    public TrainingModuleLessonPlan? LessonPlan { get; set; }
    public ICollection<TrainingModuleSessionStatusHistory> StatusHistories { get; set; } = [];
    public ICollection<TrainingModuleSchedule> Schedules { get; set; } = [];
    public ICollection<TrainingModuleInstructor> Instructors { get; set; } = [];
    public ICollection<TrainingModuleEnrollment> Enrollments { get; set; } = [];

    /// <summary>Desfase horario fijo de Cochabamba (<c>America/La_Paz</c>, UTC-04:00).</summary>
    public static readonly TimeSpan BoliviaOffset = TimeSpan.FromHours(-4);

    /// <summary>
    /// Instante de finalización de la última sesión según los horarios registrados en <c>-04:00</c>.
    /// </summary>
    public DateTimeOffset? GetLastScheduleEndsAt()
    {
        if (Schedules.Count == 0)
            return null;

        return Schedules.Max(block => new DateTimeOffset(
            block.SessionDate.ToDateTime(block.EndTime),
            BoliviaOffset
        ));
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

    /// <summary>
    /// Valida que la programación no esté cerrada, cancelada ni finalizada; de lo contrario
    /// lanza <see cref="InvalidOperationException"/> (mapeada a 409 Conflict).
    /// </summary>
    public void EnsureCanEdit(DateTimeOffset utcNow)
    {
        var status = Status?.Code?.ToUpperInvariant();
        if (status is "CANCELLED")
            throw new InvalidOperationException("No se puede modificar una programación cancelada.");

        if (status is "CLOSED")
            throw new InvalidOperationException("No se puede modificar una programación cerrada.");

        var endsAt = GetLastScheduleEndsAt();
        if (endsAt.HasValue && utcNow >= endsAt.Value)
            throw new InvalidOperationException(
                "No se puede modificar una programación que ya finalizó."
            );
    }

    /// <summary>
    /// Valida que la programación siga vigente y no esté cerrada ni cancelada; de lo contrario
    /// lanza <see cref="InvalidOperationException"/> (mapeada a 409 Conflict).
    /// </summary>
    public void EnsureCanCancel(DateTimeOffset utcNow)
    {
        var status = Status?.Code?.ToUpperInvariant();
        if (status is "CANCELLED")
            throw new InvalidOperationException("La programación ya fue cancelada.");

        if (status is "CLOSED")
            throw new InvalidOperationException("No se puede cancelar una programación cerrada.");

        var endsAt = GetLastScheduleEndsAt();
        if (endsAt.HasValue && utcNow >= endsAt.Value)
            throw new InvalidOperationException(
                "No se puede cancelar una programación que ya finalizó."
            );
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
    /// Reglas de ventana, duplicado y cupo propio de la programación. Debe
    /// invocarse sobre una lectura bloqueada y con <see cref="Enrollments"/>
    /// cargadas; un duplicado se evalúa antes que el cupo para que no consuma
    /// una plaza.
    /// </summary>
    public void EnsureCanEnroll(long personId)
    {
        var status = Status?.Code?.ToUpperInvariant();
        if (status is "CANCELLED")
            throw new SessionCancelledException();

        if (status is "CLOSED")
            throw new SessionFinishedException();

        if (!IsRegistrationOpen)
            throw new EnrollmentClosedException();

        if (Enrollments.Any(enrollment => enrollment.PersonId == personId))
            throw new AlreadyEnrolledException();

        if (Capacity is int capacity && Enrollments.Count >= capacity)
            throw new SessionFullException();
    }
}
