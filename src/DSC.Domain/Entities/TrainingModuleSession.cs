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

    public sealed record InstructorAssignmentSpec(
        InstructorType Type,
        long? PersonId,
        long? UserId,
        string? ExternalName,
        string? ExternalPhone,
        string? ExternalInstitution
    );

    public sealed record ScheduleSyncSpec(
        TrainingModuleSchedule? ExistingSchedule,
        DateOnly SessionDate,
        TimeOnly StartTime,
        TimeOnly EndTime,
        long? FacilityId,
        string? CustomLocation,
        short PartNumber,
        string? PartTitle,
        InstructorAssignmentSpec? Instructor
    );

    public sealed record ScheduleSyncRemovals(
        IReadOnlyList<TrainingModuleSchedule> RemovedSchedules,
        IReadOnlyList<TrainingModuleInstructor> RemovedInstructors
    );

    private void EnsureMutableAt(DateTimeOffset utcNow, string action, string cancelledMessage)
    {
        var status = Status?.Code?.ToUpperInvariant();
        if (status is "CANCELLED")
            throw new InvalidOperationException(cancelledMessage);

        if (status is "CLOSED")
            throw new InvalidOperationException(
                $"No se puede {action} una programación cerrada."
            );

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
    /// Valida que la programación siga vigente y no esté cerrada ni cancelada; de lo contrario
    /// lanza <see cref="InvalidOperationException"/> (mapeada a 409 Conflict).
    /// </summary>
    public void EnsureCanCancel(DateTimeOffset utcNow) =>
        EnsureMutableAt(utcNow, "cancelar", "La programación ya fue cancelada.");

    /// <summary>
    /// Actualiza cupo y apertura de inscripciones validando que el nuevo cupo no sea negativo ni
    /// menor al número actual de inscritos.
    /// </summary>
    public void UpdateDetails(bool hasCapacity, int? capacity, bool? isRegistrationOpen)
    {
        if (hasCapacity)
        {
            if (capacity is < 0)
                throw new RequestValidationException("El cupo no puede ser negativo.");

            if (capacity is int cap && cap < Enrollments.Count)
                throw new InvalidOperationException(
                    $"El cupo ({cap}) no puede ser menor a la cantidad actual de inscritos ({Enrollments.Count})."
                );

            Capacity = capacity;
        }

        if (isRegistrationOpen.HasValue)
            IsRegistrationOpen = isRegistrationOpen.Value;
    }

    /// <summary>
    /// Sincroniza los bloques horarios y sus disertantes asignados preservando inscripciones y
    /// evaluaciones existentes; devuelve las entidades desvinculadas que deben eliminarse del repositorio.
    /// </summary>
    public ScheduleSyncRemovals SyncSchedules(
        IReadOnlyList<ScheduleSyncSpec> specs,
        DateTimeOffset utcNow
    )
    {
        var removedSchedules = new List<TrainingModuleSchedule>();
        var removedInstructors = new List<TrainingModuleInstructor>();
        var survivingIds = specs
            .Where(item => item.ExistingSchedule is not null)
            .Select(item => item.ExistingSchedule!.Id)
            .ToHashSet();

        // Quitar primero instructores ligados a bloques eliminados para respetar DeleteBehavior.Restrict.
        foreach (var oldSchedule in Schedules.Where(s => !survivingIds.Contains(s.Id)).ToArray())
        {
            var boundInstructors = Instructors
                .Where(i => i.TrainingModuleScheduleId == oldSchedule.Id)
                .ToArray();
            foreach (var instructor in boundInstructors)
            {
                if (instructor.Evaluations.Count > 0)
                {
                    instructor.TrainingModuleScheduleId = null;
                }
                else
                {
                    Instructors.Remove(instructor);
                    removedInstructors.Add(instructor);
                }
            }

            Schedules.Remove(oldSchedule);
            removedSchedules.Add(oldSchedule);
        }

        foreach (var spec in specs)
        {
            TrainingModuleSchedule schedule;
            if (spec.ExistingSchedule is not null)
            {
                schedule = spec.ExistingSchedule;
                schedule.SessionDate = spec.SessionDate;
                schedule.StartTime = spec.StartTime;
                schedule.EndTime = spec.EndTime;
                schedule.FacilityId = spec.FacilityId;
                schedule.CustomLocation = spec.CustomLocation;
                schedule.PartNumber = spec.PartNumber;
                schedule.PartTitle = spec.PartTitle;
            }
            else
            {
                schedule = new TrainingModuleSchedule
                {
                    TrainingModuleSessionId = Id,
                    SessionDate = spec.SessionDate,
                    StartTime = spec.StartTime,
                    EndTime = spec.EndTime,
                    FacilityId = spec.FacilityId,
                    CustomLocation = spec.CustomLocation,
                    PartNumber = spec.PartNumber,
                    PartTitle = spec.PartTitle,
                };
                Schedules.Add(schedule);
            }

            var existingInstructor = Instructors.FirstOrDefault(item =>
                item.TrainingModuleScheduleId == schedule.Id && schedule.Id > 0
            );

            if (spec.Instructor is not null)
            {
                if (existingInstructor is not null)
                {
                    existingInstructor.ApplyAssignment(
                        spec.Instructor.Type,
                        spec.Instructor.PersonId,
                        spec.Instructor.UserId,
                        spec.Instructor.ExternalName,
                        spec.Instructor.ExternalPhone,
                        spec.Instructor.ExternalInstitution
                    );
                }
                else
                {
                    var createdInstructor = new TrainingModuleInstructor
                    {
                        TrainingModuleSessionId = Id,
                        Schedule = schedule,
                        InvitedAt = utcNow.UtcDateTime,
                    };
                    createdInstructor.ApplyAssignment(
                        spec.Instructor.Type,
                        spec.Instructor.PersonId,
                        spec.Instructor.UserId,
                        spec.Instructor.ExternalName,
                        spec.Instructor.ExternalPhone,
                        spec.Instructor.ExternalInstitution
                    );
                    Instructors.Add(createdInstructor);
                }
            }
            else if (existingInstructor is not null)
            {
                if (existingInstructor.Evaluations.Count > 0)
                    throw new InvalidOperationException(
                        "No se puede quitar un disertante que ya tiene evaluaciones registradas."
                    );

                Instructors.Remove(existingInstructor);
                removedInstructors.Add(existingInstructor);
            }
        }

        // Limpiar instructores heredados sin bloque si ahora cada bloque define el suyo.
        if (specs.Any(spec => spec.Instructor is not null))
        {
            foreach (
                var legacy in Instructors
                    .Where(item =>
                        item.Id > 0
                        && item.TrainingModuleScheduleId is null
                        && item.Evaluations.Count == 0
                    )
                    .ToArray()
            )
            {
                Instructors.Remove(legacy);
                removedInstructors.Add(legacy);
            }
        }

        return new ScheduleSyncRemovals(removedSchedules, removedInstructors);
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
