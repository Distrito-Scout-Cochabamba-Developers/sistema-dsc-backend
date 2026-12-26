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

    /// <summary>
    /// Instante de finalización de la última sesión no cancelada según los horarios registrados en
    /// <c>-04:00</c>; null si no queda ninguna.
    /// </summary>
    public DateTimeOffset? GetLastScheduleEndsAt() =>
        Schedules
            .Where(block => !block.IsCancelled)
            .Select(block =>
                (DateTimeOffset?)
                    new DateTimeOffset(block.SessionDate.ToDateTime(block.EndTime), BoliviaOffset)
            )
            .Max();

    /// <summary>
    /// Instante de inicio de la primera sesión no cancelada en <c>-04:00</c>; null si no queda ninguna.
    /// </summary>
    public DateTimeOffset? GetFirstScheduleStartsAt() =>
        Schedules
            .Where(block => !block.IsCancelled)
            .Select(block =>
                (DateTimeOffset?)
                    new DateTimeOffset(block.SessionDate.ToDateTime(block.StartTime), BoliviaOffset)
            )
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

    public sealed record ScheduleSyncSpec(
        TrainingModuleSchedule? ExistingSchedule,
        DateOnly SessionDate,
        TimeOnly StartTime,
        TimeOnly EndTime,
        long? FacilityId,
        string? CustomLocation,
        short PartNumber,
        string? PartTitle,
        SessionModality Modality,
        InstructorAssignmentSpec Instructor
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
    /// Sincroniza las sesiones y sus disertantes; devuelve las desvinculadas, que deben eliminarse del
    /// repositorio. Las sesiones canceladas se conservan aunque no vengan en <paramref name="specs"/>.
    /// </summary>
    public ScheduleSyncRemovals SyncSchedules(
        IReadOnlyList<ScheduleSyncSpec> specs,
        DateTimeOffset utcNow
    )
    {
        var removedSchedules = new List<TrainingModuleSchedule>();
        var removedInstructors = new List<TrainingModuleInstructor>();
        var surviving = specs
            .Select(item => item.ExistingSchedule)
            .OfType<TrainingModuleSchedule>();
        if (surviving.Any(schedule => schedule.IsCancelled))
            throw new InvalidOperationException("No se puede modificar una sesión cancelada.");

        foreach (
            var oldSchedule in Schedules
                .Where(schedule => !schedule.IsCancelled)
                .Except(surviving)
                .ToArray()
        )
        {
            if (oldSchedule.Instructor is { } instructor)
            {
                if (instructor.Evaluations.Count > 0)
                    throw new InvalidOperationException(
                        "No se puede quitar una sesión cuyo disertante ya tiene evaluaciones registradas."
                    );
                removedInstructors.Add(instructor);
            }

            Schedules.Remove(oldSchedule);
            removedSchedules.Add(oldSchedule);
        }

        foreach (var spec in specs)
        {
            var schedule = spec.ExistingSchedule;
            if (schedule is null)
            {
                schedule = new TrainingModuleSchedule { TrainingModuleSessionId = Id };
                Schedules.Add(schedule);
            }

            schedule.SessionDate = spec.SessionDate;
            schedule.StartTime = spec.StartTime;
            schedule.EndTime = spec.EndTime;
            schedule.FacilityId = spec.FacilityId;
            schedule.CustomLocation = spec.CustomLocation;
            schedule.PartNumber = spec.PartNumber;
            schedule.PartTitle = spec.PartTitle;
            schedule.Modality = spec.Modality;

            schedule.Instructor ??= new TrainingModuleInstructor
            {
                Schedule = schedule,
                InvitedAt = utcNow.UtcDateTime,
            };
            schedule.Instructor.ApplyAssignment(
                spec.Instructor.Type,
                spec.Instructor.PersonId,
                spec.Instructor.UserId,
                spec.Instructor.ExternalName,
                spec.Instructor.ExternalPhone,
                spec.Instructor.ExternalInstitution
            );
        }

        return new ScheduleSyncRemovals(removedSchedules, removedInstructors);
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
    /// Inscripciones que deben cancelarse porque su persona pasó a ser disertante. Exige la lista de
    /// asistencia de las sesiones cargada.
    /// </summary>
    /// <param name="previousInstructorIds">Personas que ya eran disertantes antes del cambio.</param>
    /// <exception cref="InvalidOperationException">
    /// Un disertante nuevo ya tiene asistencia anotada, que no puede descartarse: 409.
    /// </exception>
    public IReadOnlyList<TrainingModuleEnrollment> GetEnrollmentsOfInstructors(
        IReadOnlySet<long> previousInstructorIds
    )
    {
        var enrolled = Enrollments.Where(enrollment => IsTaughtBy(enrollment.PersonId)).ToArray();
        if (Schedules.All(block => block.AttendanceList is null))
            return enrolled;

        if (enrolled.Any(enrollment => !previousInstructorIds.Contains(enrollment.PersonId)))
            throw new InvalidOperationException(
                "No se puede asignar como disertante a una persona inscrita en esta programación cuando ya se anotó asistencia."
            );
        return [];
    }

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
