using DSC.Domain.Entities;
using DSC.Domain.Enums;

namespace DSC.Application.DTOs;

public record class UserRefDto(long UserId, long PersonId, string FullName)
{
    public static UserRefDto From(User user) => new(user.Id, user.PersonId, user.Person.FullName);
}

public record class AttendeeDto(
    long EnrollmentId,
    long PersonId,
    string FirstName,
    string LastName,
    string CiNumber,
    string? CiExtension,
    string AttendeeType,
    bool? Present
)
{
    public const string Leader = "LEADER";
    public const string Rover = "ROVER";
    public const string RoverWithoutAccount = "ROVER_WITHOUT_ACCOUNT";
    public const string Unknown = "UNKNOWN";

    /// <summary>Tipo de inscrito según lo guardado al inscribirse, no según su ficha o cuenta actuales.</summary>
    public static string TypeOf(TrainingModuleEnrollment enrollment) =>
        enrollment.FormationCondition switch
        {
            FormationConditionCodes.Leader => Leader,
            FormationConditionCodes.Rover => enrollment.HadAccount ? Rover : RoverWithoutAccount,
            _ => Unknown,
        };

    public static AttendeeDto From(TrainingModuleEnrollment enrollment, bool? present)
    {
        var person = enrollment.Person;
        return new(
            enrollment.Id,
            person.Id,
            Join(person.FirstName, person.MiddleName),
            Join(person.FirstLastName, person.SecondLastName),
            person.IdCard,
            person.IdCardExtension,
            TypeOf(enrollment),
            present
        );
    }

    private static string Join(params string?[] parts) =>
        string.Join(" ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
}

public record class AttendanceListDto(
    long ScheduleId,
    long ProgrammingId,
    string ModuleName,
    DateOnly SessionDate,
    bool Cancelled,
    bool IsRecorded,
    UserRefDto? RecordedBy,
    DateTime? RecordedAt,
    bool CanRecord,
    bool CanCorrect,
    IReadOnlyList<AttendeeDto> Attendees
)
{
    /// <param name="schedule">Sesión con módulo, estado e inscritos cargados.</param>
    public static AttendanceListDto From(
        TrainingModuleSchedule schedule,
        AttendanceList? list,
        bool canRecord,
        bool canCorrect
    )
    {
        var presence = list?.Entries.ToDictionary(
            entry => entry.TrainingModuleEnrollmentId,
            entry => entry.Present
        );
        return new(
            schedule.Id,
            schedule.TrainingModuleSessionId,
            schedule.Session.TrainingModule.Name,
            schedule.SessionDate,
            schedule.IsEffectivelyCancelled,
            list is not null,
            list is null ? null : UserRefDto.From(list.RecordedByUser),
            list?.RecordedAt,
            canRecord,
            canCorrect,
            schedule
                .Session.Enrollments.Select(enrollment =>
                    AttendeeDto.From(
                        enrollment,
                        presence?.TryGetValue(enrollment.Id, out var present) == true
                            ? present
                            : null
                    )
                )
                .OrderBy(attendee => attendee.LastName, StringComparer.CurrentCulture)
                .ThenBy(attendee => attendee.FirstName, StringComparer.CurrentCulture)
                .ThenBy(attendee => attendee.EnrollmentId)
                .ToArray()
        );
    }
}

public record class AttendanceSessionDto(
    long ScheduleId,
    long ProgrammingId,
    string ModuleName,
    short PartNumber,
    DateOnly SessionDate,
    string StartTime,
    string EndTime,
    bool Cancelled,
    bool IsRecorded,
    bool CanRecord
);

public record class RecordAttendanceListDto(IReadOnlyList<AttendanceEntryDto?>? Entries);

public record class CorrectAttendanceListDto(
    IReadOnlyList<AttendanceEntryDto?>? Entries,
    string? Reason
);

public record class AttendanceEntryDto(long? EnrollmentId, bool? Present);
