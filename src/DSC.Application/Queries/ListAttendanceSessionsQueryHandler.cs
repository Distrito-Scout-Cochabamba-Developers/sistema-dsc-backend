using System.Globalization;
using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

/// <summary>Sesiones cuya lista de asistencia puede anotar el usuario.</summary>
public class ListAttendanceSessionsQueryHandler(
    IAttendanceListRepository repository,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public const string MineScope = "mine";
    public const string AllScope = "all";

    public async Task<IReadOnlyList<AttendanceSessionDto>> HandleAsync(
        string? scope,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default
    )
    {
        long? instructorPersonId = (scope ?? MineScope).ToLowerInvariant() switch
        {
            MineScope => currentUser.PersonId ?? throw new ResourceAccessDeniedException(),
            AllScope => AttendanceListAccess.HasRegistrationRole(currentUser)
                ? null
                : throw new ResourceAccessDeniedException(),
            _ => throw new RequestValidationException("scope debe ser 'mine' o 'all'."),
        };

        var schedules = await repository.ListSchedulesAsync(
            from,
            to,
            instructorPersonId,
            cancellationToken
        );
        var recorded = await repository.ListRecordedScheduleIdsAsync(
            schedules.Select(schedule => schedule.Id).ToArray(),
            cancellationToken
        );
        var now = clock.GetUtcNow();
        return schedules
            .OrderBy(schedule => schedule.SessionDate)
            .ThenBy(schedule => schedule.StartTime)
            .ThenBy(schedule => schedule.Id)
            .Select(schedule =>
            {
                var isRecorded = recorded.Contains(schedule.Id);
                var block = isRecorded
                    ? null
                    : AttendanceSchedule.GetRecordingBlock(schedule, currentUser, now);
                return new AttendanceSessionDto(
                    schedule.Id,
                    schedule.TrainingModuleSessionId,
                    schedule.Session.TrainingModule.Name,
                    schedule.PartNumber,
                    schedule.SessionDate,
                    schedule.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture),
                    schedule.EndTime.ToString("HH:mm", CultureInfo.InvariantCulture),
                    schedule.IsEffectivelyCancelled,
                    isRecorded,
                    !isRecorded && block is null,
                    AttendanceRecordingBlockCodes.Of(block)
                );
            })
            .ToArray();
    }
}
