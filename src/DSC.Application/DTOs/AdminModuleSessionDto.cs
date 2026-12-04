using DSC.Domain.Entities;

namespace DSC.Application.DTOs;

/// <summary>
/// Bloque horario detallado de una programación en la vista administrativa.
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
    CalendarSessionInstructorDto? Instructor
);

/// <summary>
/// Programación detallada para administración de módulos (con bloques, cupo e inmutabilidad).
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
    bool IsEditable
);

/// <summary>
/// Cuerpo opcional para cancelar una programación de módulo (`POST /api/v1/admin/sessions/{id}/cancel`).
/// </summary>
public record class CancelTrainingModuleSessionDto(string? Reason = null);

internal static class AdminSessionMapping
{
    public static AdminModuleSessionDto ToDto(TrainingModuleSession session, DateTimeOffset utcNow)
    {
        var blocks = session
            .Schedules.OrderBy(block => block.PartNumber)
            .ThenBy(block => block.SessionDate)
            .ThenBy(block => block.StartTime)
            .ThenBy(block => block.Id)
            .ToArray();

        if (blocks.Length == 0)
            throw new InvalidOperationException(
                $"La programación {session.Id} no tiene bloques de horario."
            );

        var startsAt = blocks.Min(block =>
            CalendarSessionMapping.At(block.SessionDate, block.StartTime)
        );
        var endsAt = blocks.Max(block =>
            CalendarSessionMapping.At(block.SessionDate, block.EndTime)
        );

        var fallbackInstructor = session.Instructors.FirstOrDefault(instructor =>
            instructor.TrainingModuleScheduleId is null
        );

        var scheduleDtos = blocks
            .Select(block =>
            {
                var instructorEntity =
                    block.Instructor
                    ?? session.Instructors.FirstOrDefault(i =>
                        i.TrainingModuleScheduleId == block.Id
                    )
                    ?? fallbackInstructor;
                return new AdminModuleScheduleDto(
                    block.Id,
                    block.PartNumber,
                    block.PartTitle,
                    block.SessionDate,
                    block.StartTime,
                    block.EndTime,
                    block.FacilityId,
                    block.Facility?.Name,
                    block.CustomLocation,
                    instructorEntity is null
                        ? null
                        : CalendarSessionMapping.MapInstructor(instructorEntity)
                );
            })
            .ToArray();

        var enrolledCount = session.Enrollments.Count;
        var capacity = session.Capacity;
        int? remaining = capacity is null ? null : Math.Max(0, capacity.Value - enrolledCount);
        var status = CalendarSessionMapping.MapStatus(session.Status?.Code, remaining);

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
