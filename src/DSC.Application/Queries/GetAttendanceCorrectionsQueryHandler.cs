using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public record AttendanceCorrectionDto(
    long Id,
    long EnrollmentId,
    string AttendeeFullName,
    string AttendeeType,
    bool PreviousPresent,
    bool NewPresent,
    string? Reason,
    UserRefDto CorrectedBy,
    DateTime CorrectedAt
);

public class GetAttendanceCorrectionsQueryHandler(
    IAttendanceListRepository repository,
    ICurrentUser currentUser
)
{
    public async Task<IReadOnlyList<AttendanceCorrectionDto>> HandleAsync(
        long scheduleId,
        CancellationToken cancellationToken
    )
    {
        await AttendanceSchedule.FindAuthorizedAsync(
            scheduleId,
            repository,
            currentUser,
            cancellationToken
        );
        var corrections = await repository.ListCorrectionsAsync(scheduleId, cancellationToken);
        return corrections
            .Select(c => new AttendanceCorrectionDto(
                c.Id,
                c.AttendanceListEntry.TrainingModuleEnrollmentId,
                c.AttendanceListEntry.Enrollment.Person.FullName,
                c.AttendanceListEntry.Enrollment.RoverWithoutAccount == true
                    ? AttendeeDto.RoverWithoutAccount
                    : AttendeeDto.Leader,
                c.PreviousPresent,
                c.NewPresent,
                c.Reason,
                UserRefDto.From(c.CorrectedByUser),
                c.CorrectedAt
            ))
            .ToArray();
    }
}
