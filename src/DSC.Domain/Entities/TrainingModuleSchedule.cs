using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>
/// Sesión de una programación, con horario, modalidad, estado y disertante propios.
/// </summary>
public class TrainingModuleSchedule
{
    public const int CancellationReasonMaxLength = 255;

    public long Id { get; set; }
    public long TrainingModuleSessionId { get; set; }
    public long? FacilityId { get; set; }
    public string? CustomLocation { get; set; }
    public short PartNumber { get; set; } = 1;
    public string? PartTitle { get; set; }
    public DateOnly SessionDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public SessionModality Modality { get; set; } = SessionModality.InPerson;
    public TrainingSessionStatus Status { get; private set; } = TrainingSessionStatus.Scheduled;
    public DateTime? CancelledAt { get; private set; }
    public long? CancelledByUserId { get; private set; }
    public string? CancellationReason { get; private set; }

    /// <summary>Solo la cancelación propia; ver <see cref="IsEffectivelyCancelled"/>.</summary>
    public bool IsCancelled => Status == TrainingSessionStatus.Cancelled;

    /// <summary>Cancelada por sí misma o con toda su programación.</summary>
    public bool IsEffectivelyCancelled => IsCancelled || Session.IsCancelled;

    public DateTimeOffset StartsAt =>
        new(SessionDate.ToDateTime(StartTime), TrainingModuleSession.BoliviaOffset);

    public DateTimeOffset EndsAt =>
        new(SessionDate.ToDateTime(EndTime), TrainingModuleSession.BoliviaOffset);

    // Navegación
    public TrainingModuleSession Session { get; set; } = null!;
    public Facility? Facility { get; set; }
    public TrainingModuleInstructor? Instructor { get; set; }
    public AttendanceList? AttendanceList { get; set; }
    public User? CancelledByUser { get; set; }

    /// <summary>
    /// Por qué no se anota su lista en <paramref name="utcNow"/>, o null si se puede. Exige la programación
    /// con su estado y todas sus sesiones cargadas.
    /// </summary>
    /// <param name="closesWithProgramming">
    /// Si el plazo termina con la última sesión no cancelada de la programación.
    /// </param>
    public AttendanceRecordingBlock? GetAttendanceRecordingBlock(
        DateTimeOffset utcNow,
        bool closesWithProgramming
    )
    {
        if (IsEffectivelyCancelled)
            return AttendanceRecordingBlock.Cancelled;
        if (utcNow < StartsAt)
            return AttendanceRecordingBlock.NotStarted;
        if (closesWithProgramming && utcNow >= Session.GetLastScheduleEndsAt())
            return AttendanceRecordingBlock.Closed;
        return null;
    }

    internal void Apply(
        ScheduleDetails details,
        TrainingModuleSession.InstructorAssignmentSpec instructor,
        DateTimeOffset utcNow
    )
    {
        details.EnsureValid();
        SessionDate = details.SessionDate;
        StartTime = details.StartTime;
        EndTime = details.EndTime;
        FacilityId = details.FacilityId;
        CustomLocation = details.CustomLocation;
        PartNumber = details.PartNumber;
        PartTitle = details.PartTitle;
        Modality = details.Modality!.Value;

        Instructor ??= new TrainingModuleInstructor
        {
            Schedule = this,
            InvitedAt = utcNow.UtcDateTime,
        };
        Instructor.ApplyAssignment(
            instructor.Type,
            instructor.PersonId,
            instructor.UserId,
            instructor.ExternalName,
            instructor.ExternalPhone,
            instructor.ExternalInstitution
        );
    }

    /// <exception cref="InvalidOperationException">Ya estaba cancelada o tiene asistencia anotada: 409.</exception>
    internal void Cancel(DateTimeOffset utcNow, long cancelledByUserId, string? reason)
    {
        if (IsCancelled)
            throw new InvalidOperationException("La sesión ya fue cancelada.");
        // Una lista anotada prueba que la sesión se realizó: cancelarla descartaría esa evidencia.
        if (AttendanceList is not null)
            throw new InvalidOperationException(
                "No se puede cancelar una sesión con asistencia anotada."
            );

        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmed is { Length: > CancellationReasonMaxLength })
            throw new RequestValidationException(
                $"El motivo de cancelación no puede superar los {CancellationReasonMaxLength} caracteres."
            );

        Status = TrainingSessionStatus.Cancelled;
        CancelledAt = utcNow.UtcDateTime;
        CancelledByUserId = cancelledByUserId;
        CancellationReason = trimmed;
    }
}
