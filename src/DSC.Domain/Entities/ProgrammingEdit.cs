using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>Valores solicitados para una sesión.</summary>
/// <param name="Id">Sesión existente a la que se refieren; null para una nueva o por su mismo horario.</param>
/// <param name="Modality">null si la solicitud no indicó una conocida.</param>
public sealed record ScheduleDetails(
    long? Id,
    DateOnly SessionDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    long? FacilityId,
    string? CustomLocation,
    short PartNumber,
    string? PartTitle,
    SessionModality? Modality
)
{
    public DateTimeOffset StartsAt =>
        new(SessionDate.ToDateTime(StartTime), TrainingModuleSession.BoliviaOffset);

    public DateTimeOffset EndsAt =>
        new(SessionDate.ToDateTime(EndTime), TrainingModuleSession.BoliviaOffset);

    public void EnsureValid()
    {
        if (EndTime <= StartTime)
            throw new RequestValidationException(
                "La hora de fin debe ser posterior a la hora de inicio."
            );
        if (CustomLocation is { Length: > 200 })
            throw new RequestValidationException(
                "Los detalles del lugar o el enlace no pueden superar los 200 caracteres."
            );
        if (Modality is null)
            throw new RequestValidationException(
                "Indica la modalidad de cada sesión: IN_PERSON o VIRTUAL."
            );
        if (Modality == SessionModality.Virtual && FacilityId.HasValue)
            throw new RequestValidationException("Una sesión virtual no lleva lugar.");
    }

    public void EnsureStartsFrom(DateTimeOffset utcNow)
    {
        if (StartsAt < utcNow)
            throw new RequestValidationException(
                "No se puede programar una sesión en una fecha u hora pasada."
            );
    }

    internal bool HasSameTimeAs(TrainingModuleSchedule schedule) =>
        schedule.SessionDate == SessionDate
        && schedule.StartTime == StartTime
        && schedule.EndTime == EndTime;
}

/// <param name="HasCapacity">Si se pidió cambiar el cupo; con <paramref name="Capacity"/> null queda sin límite.</param>
/// <param name="IsRegistrationOpen">null conserva el valor actual.</param>
public sealed record ProgrammingEditRequest(
    IReadOnlyList<ScheduleDetails> Schedules,
    bool HasCapacity,
    int? Capacity,
    bool? IsRegistrationOpen
);

/// <summary>Lo que una edición aplicada deja por eliminar.</summary>
public sealed record ProgrammingEditEffects(
    IReadOnlyList<TrainingModuleSchedule> RemovedSchedules,
    IReadOnlyList<TrainingModuleEnrollment> ReleasedEnrollments
);

/// <summary>
/// Edición cuyas sesiones, lugares y cupo máximo ya se admitieron; la crea
/// <see cref="TrainingModuleSession.PlanEdit"/>. No cambia nada hasta <see cref="Apply"/>.
/// </summary>
public sealed class ProgrammingEdit
{
    private readonly TrainingModuleSession session;
    private readonly ProgrammingEditRequest request;
    private readonly DateTimeOffset utcNow;
    private readonly List<(ScheduleDetails Details, TrainingModuleSchedule? Existing)> blocks = [];

    internal ProgrammingEdit(
        TrainingModuleSession session,
        ProgrammingEditRequest request,
        IReadOnlyDictionary<long, Facility> facilities,
        DateTimeOffset utcNow
    )
    {
        this.session = session;
        this.request = request;
        this.utcNow = utcNow;

        session.EnsureCanEdit(utcNow);
        if (request.Schedules.Count == 0)
            throw new RequestValidationException("La programación debe tener al menos una sesión.");
        MatchSchedules();
        if (request.Schedules.Max(details => details.EndsAt) <= utcNow)
            throw new RequestValidationException(
                "La última sesión debe finalizar en una fecha y hora posterior a la actual."
            );
        EnsurePlacesFit(facilities);
    }

    /// <summary>Decide la edición completa y, solo si se admite, cambia la programación.</summary>
    /// <param name="instructors">Disertante de cada sesión solicitada, en el mismo orden.</param>
    /// <param name="hasRecordedAttendance">Si alguna sesión de la programación tiene asistencia anotada.</param>
    /// <exception cref="RequestValidationException">El cupo es negativo: 400.</exception>
    /// <exception cref="InvalidOperationException">Contradice inscritos, asistencia o evaluaciones: 409.</exception>
    public ProgrammingEditEffects Apply(
        IReadOnlyList<TrainingModuleSession.InstructorAssignmentSpec> instructors,
        bool hasRecordedAttendance
    )
    {
        if (instructors.Count != blocks.Count)
            throw new ArgumentException("Cada sesión necesita su disertante.", nameof(instructors));

        var attendance =
            hasRecordedAttendance
            || session.Schedules.Any(schedule => schedule.AttendanceList is not null);
        if (attendance && ChangesStructure())
            throw new InvalidOperationException(
                "No se pueden agregar, quitar ni cambiar fechas u horarios de sesiones con asistencia anotada."
            );
        EnsureCapacityCoversEnrolled();
        var effects = new ProgrammingEditEffects(
            GetRemovedSchedules(),
            GetReleasedEnrollments(instructors, attendance)
        );

        if (request.HasCapacity)
            session.Capacity = request.Capacity;
        session.IsRegistrationOpen = request.IsRegistrationOpen ?? session.IsRegistrationOpen;
        foreach (var schedule in effects.RemovedSchedules)
            session.Schedules.Remove(schedule);
        foreach (var ((details, existing), instructor) in blocks.Zip(instructors))
        {
            if (existing is null)
                session.AddSchedule(details, instructor, utcNow);
            else
                existing.Apply(details, instructor, utcNow);
        }
        return effects;
    }

    private IEnumerable<TrainingModuleSchedule> CurrentSchedules =>
        session.Schedules.Where(schedule => !schedule.IsCancelled);

    private void MatchSchedules()
    {
        var claimed = new HashSet<TrainingModuleSchedule>();
        foreach (var details in request.Schedules)
        {
            details.EnsureValid();
            var existing = details.Id is long id
                ? session.Schedules.FirstOrDefault(schedule => schedule.Id == id)
                    ?? throw new RequestValidationException(
                        $"La sesión '{id}' no pertenece a la programación."
                    )
                : CurrentSchedules.FirstOrDefault(schedule =>
                    !claimed.Contains(schedule)
                    && schedule.PartNumber == details.PartNumber
                    && details.HasSameTimeAs(schedule)
                );
            if (existing is { IsCancelled: true })
                throw new InvalidOperationException("No se puede modificar una sesión cancelada.");
            if (existing is not null && !claimed.Add(existing))
                throw new RequestValidationException(
                    "Las sesiones no pueden repetir el mismo identificador."
                );
            if (existing is null || !details.HasSameTimeAs(existing))
                details.EnsureStartsFrom(utcNow);
            blocks.Add((details, existing));
        }
    }

    private void EnsurePlacesFit(IReadOnlyDictionary<long, Facility> facilities)
    {
        var current = CurrentSchedules
            .Select(schedule => schedule.FacilityId)
            .OfType<long>()
            .ToHashSet();
        var places = ProgrammingPlaces.Resolve(request.Schedules, facilities, current);

        // Reducir la capacidad de un lugar no invalida lo ya programado: solo se exige al cambiar cupo o lugar.
        var capacity = request.HasCapacity ? request.Capacity : session.Capacity;
        if (capacity != session.Capacity || !current.SetEquals(places.FacilityIds))
            places.EnsureFits(capacity);
    }

    private bool ChangesStructure() =>
        blocks.Count != CurrentSchedules.Count()
        || blocks.Any(block =>
            block.Existing is null || !block.Details.HasSameTimeAs(block.Existing)
        );

    /// <summary>
    /// Cuenta también a quienes esta misma edición dará de baja: cupo y disertante se cambian en dos pasos.
    /// </summary>
    private void EnsureCapacityCoversEnrolled()
    {
        if (!request.HasCapacity || request.Capacity is not int capacity)
            return;
        if (capacity < 0)
            throw new RequestValidationException("El cupo no puede ser negativo.");
        if (capacity < session.Enrollments.Count)
            throw new InvalidOperationException(
                $"El cupo ({capacity}) no puede ser menor a la cantidad actual de inscritos ({session.Enrollments.Count})."
            );
    }

    private TrainingModuleSchedule[] GetRemovedSchedules()
    {
        var removed = CurrentSchedules
            .Except(blocks.Select(block => block.Existing).OfType<TrainingModuleSchedule>())
            .ToArray();
        if (removed.Any(schedule => schedule.Instructor is { Evaluations.Count: > 0 }))
            throw new InvalidOperationException(
                "No se puede quitar una sesión cuyo disertante ya tiene evaluaciones registradas."
            );
        return removed;
    }

    private TrainingModuleEnrollment[] GetReleasedEnrollments(
        IReadOnlyList<TrainingModuleSession.InstructorAssignmentSpec> instructors,
        bool attendance
    )
    {
        var teaching = instructors
            .Where(instructor => instructor.Type == InstructorType.Internal)
            .Select(instructor => instructor.PersonId)
            .OfType<long>()
            .ToHashSet();
        var enrolled = session
            .Enrollments.Where(enrollment => teaching.Contains(enrollment.PersonId))
            .ToArray();
        if (!attendance)
            return enrolled;

        var previous = CurrentSchedules
            .Select(schedule => schedule.Instructor?.PersonId)
            .ToHashSet();
        if (enrolled.Any(enrollment => !previous.Contains(enrollment.PersonId)))
            throw new InvalidOperationException(
                "No se puede asignar como disertante a una persona inscrita en esta programación cuando ya se anotó asistencia."
            );
        return [];
    }
}
