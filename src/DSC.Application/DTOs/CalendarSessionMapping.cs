using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.DTOs;

internal static class CalendarSessionMapping
{
    /// <summary>Hora de pared de Cochabamba; los schedules no guardan zona.</summary>
    internal static readonly TimeSpan BoliviaOffset = TrainingModuleSession.BoliviaOffset;

    internal const string AuthenticatedEnrollmentSourceCode = "AUTHENTICATED_USER";
    internal const string AuthenticatedEnrollmentSourceName = "Usuario autenticado";
    internal const string PendingLocation = "Lugar por confirmar";
    internal const string DefaultSessionStatusCode = "PLANNED";

    public static DateTimeOffset At(DateOnly date, TimeOnly time) =>
        new(date.ToDateTime(time), BoliviaOffset);

    public static CalendarSessionDto ToDto(
        TrainingModuleSession session,
        long? currentPersonId,
        DateTimeOffset utcNow
    )
    {
        var blocks = HeldOrAll(OrderedSchedules(session));
        var first = blocks[0];
        var locationParts = new List<string>();
        var seenLocations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var block in blocks)
        {
            foreach (var part in BlockLocationParts(block))
            {
                if (seenLocations.Add(part))
                    locationParts.Add(part);
            }
        }
        var location = locationParts.Count > 0 ? string.Join(" · ", locationParts) : null;
        var lines = session
            .TrainingModule.ModuleLines.Select(link => link.TrainingLine)
            .OrderBy(item => item.Code)
            .Select(item => new CalendarTrainingLineDto(item.Code, item.Name))
            .ToArray();
        var line = lines.FirstOrDefault();
        var mandatoryLevels = session
            .TrainingModule.MandatoryLevels()
            .Select(level => new CalendarTrainingLevelDto(level.Code, level.Name))
            .ToArray();
        var schedules = blocks
            .Select(block => new CalendarScheduleDto(
                At(block.SessionDate, block.StartTime),
                At(block.SessionDate, block.EndTime)
            ))
            .OrderBy(schedule => schedule.StartsAt)
            .ThenBy(schedule => schedule.EndsAt)
            .ToArray();

        var enrolledCount = session.Enrollments.Count;
        var capacity = session.Capacity;
        int? remaining = capacity is null ? null : Math.Max(0, capacity.Value - enrolledCount);
        var enrollmentBlock = session.GetEnrollmentBlock(utcNow);
        var isEnrolled =
            currentPersonId is long personId
            && session.Enrollments.Any(enrollment => enrollment.PersonId == personId);
        var statusCode = MapStatus(session, enrollmentBlock);
        var instructors = blocks
            .Select(block => block.Instructor)
            .OfType<TrainingModuleInstructor>()
            .Select(MapInstructor)
            .ToArray();

        return new CalendarSessionDto(
            session.Id,
            session.TrainingModuleId.ToString(),
            session.TrainingModule.Name,
            line?.Code ?? string.Empty,
            line?.Name ?? string.Empty,
            At(first.SessionDate, first.StartTime),
            blocks.Max(block => At(block.SessionDate, block.EndTime)),
            location,
            statusCode,
            capacity,
            enrolledCount,
            remaining,
            isEnrolled,
            enrollmentBlock is null,
            isEnrolled && session.GetEnrollmentCancellationBlock(utcNow) is null,
            currentPersonId is long speakerId && session.IsTaughtBy(speakerId),
            lines,
            mandatoryLevels,
            schedules,
            instructors.FirstOrDefault(),
            instructors
        );
    }

    private static IEnumerable<string> BlockLocationParts(TrainingModuleSchedule block)
    {
        var details = block.CustomLocation?.Trim();
        if (block.Facility is not null)
            yield return block.Facility.Name;
        else if (string.IsNullOrEmpty(details) && block.Modality == SessionModality.InPerson)
            yield return PendingLocation;

        if (!string.IsNullOrEmpty(details))
            yield return details;
    }

    internal static CalendarSessionInstructorDto MapInstructor(
        TrainingModuleInstructor instructor
    ) =>
        instructor.InstructorType == InstructorType.External
            ? new CalendarSessionInstructorDto(
                "EXTERNAL",
                instructor.ExternalName ?? string.Empty,
                instructor.ExternalPhone,
                instructor.ExternalInstitution,
                null,
                null,
                instructor.Schedule.PartNumber
            )
            : new CalendarSessionInstructorDto(
                "INTERNAL",
                instructor.Person?.FullName ?? string.Empty,
                null,
                null,
                instructor.PersonId,
                instructor.UserId,
                instructor.Schedule.PartNumber
            );

    /// <summary>Sesiones de la programación por parte, fecha y hora, incluidas las canceladas.</summary>
    internal static TrainingModuleSchedule[] OrderedSchedules(TrainingModuleSession session)
    {
        var blocks = session
            .Schedules.OrderBy(block => block.PartNumber)
            .ThenBy(block => block.SessionDate)
            .ThenBy(block => block.StartTime)
            .ThenBy(block => block.Id)
            .ToArray();
        return blocks.Length > 0
            ? blocks
            : throw new InvalidOperationException(
                $"La programación {session.Id} no tiene sesiones."
            );
    }

    /// <summary>Sesiones no canceladas; todas si no queda ninguna, para seguir mostrando sus fechas.</summary>
    internal static TrainingModuleSchedule[] HeldOrAll(TrainingModuleSchedule[] blocks)
    {
        var held = blocks.Where(block => !block.IsCancelled).ToArray();
        return held.Length > 0 ? held : blocks;
    }

    internal static string MapStatus(
        TrainingModuleSession session,
        EnrollmentBlock? enrollmentBlock
    )
    {
        switch (enrollmentBlock)
        {
            case EnrollmentBlock.Cancelled:
                return "CANCELLED";
            case EnrollmentBlock.Finished:
                return "FINISHED";
        }

        if (session.Capacity is int capacity && session.Enrollments.Count >= capacity)
            return "FULL";

        return session.Status?.Code?.ToUpperInvariant() switch
        {
            "OPEN" => "OPEN",
            "IN_PROGRESS" => "IN_PROGRESS",
            _ => "SCHEDULED",
        };
    }
}
