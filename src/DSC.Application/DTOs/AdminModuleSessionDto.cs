using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.DTOs;

/// <summary>
/// Sesión de una programación en la vista administrativa.
/// </summary>
public record class AdminModuleScheduleDto(
    long Id,
    short PartNumber,
    string? PartTitle,
    DateOnly SessionDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    long? FacilityId,
    string? FacilityName,
    string? CustomLocation,
    string Modality,
    string Status,
    DateTime? CancelledAt,
    string? CancelledBy,
    string? CancellationReason,
    CalendarSessionInstructorDto? Instructor
);

/// <summary>
/// Programación detallada para administración de módulos (con bloques, cupo e inmutabilidad).
/// <c>cancelledEnrollments</c> solo viene al editar: nombres de quienes dejaron de estar inscritos al pasar a ser disertantes.
/// </summary>
public record class AdminModuleSessionDto(
    long Id,
    long TrainingModuleId,
    string ModuleName,
    IReadOnlyList<AdminModuleScheduleDto> Schedules,
    int? Capacity,
    int EnrolledCount,
    string Status,
    bool IsRegistrationOpen,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool IsEditable,
    IReadOnlyList<string>? CancelledEnrollments = null
);

/// <summary>
/// Cuerpo opcional para cancelar una programación (`POST /api/v1/admin/sessions/{id}/cancel`) o una de sus
/// sesiones (`POST /api/v1/admin/sessions/{id}/schedules/{scheduleId}/cancel`).
/// </summary>
public record class CancelTrainingModuleSessionDto(string? Reason = null);

internal static class AdminSessionMapping
{
    public static AdminModuleSessionDto ToDto(TrainingModuleSession session, DateTimeOffset utcNow)
    {
        var blocks = CalendarSessionMapping.OrderedSchedules(session);
        var held = CalendarSessionMapping.HeldOrAll(blocks);
        var startsAt = held.Min(block =>
            CalendarSessionMapping.At(block.SessionDate, block.StartTime)
        );
        var endsAt = held.Max(block => CalendarSessionMapping.At(block.SessionDate, block.EndTime));

        var scheduleDtos = blocks
            .Select(block => new AdminModuleScheduleDto(
                block.Id,
                block.PartNumber,
                block.PartTitle,
                block.SessionDate,
                block.StartTime,
                block.EndTime,
                block.FacilityId,
                block.Facility?.Name,
                block.CustomLocation,
                block.Modality.ToCode(),
                block.Status.ToCode(),
                block.CancelledAt,
                block.CancelledByUser?.Person.FullName,
                block.CancellationReason,
                block.Instructor is null
                    ? null
                    : CalendarSessionMapping.MapInstructor(block.Instructor)
            ))
            .ToArray();

        var enrolledCount = session.Enrollments.Count;
        var capacity = session.Capacity;
        var status = CalendarSessionMapping.MapStatus(session, session.GetEnrollmentBlock(utcNow));

        return new AdminModuleSessionDto(
            session.Id,
            session.TrainingModuleId,
            session.TrainingModule.Name,
            scheduleDtos,
            capacity,
            enrolledCount,
            status,
            session.IsRegistrationOpen,
            startsAt,
            endsAt,
            session.CanEditAt(utcNow)
        );
    }
}
