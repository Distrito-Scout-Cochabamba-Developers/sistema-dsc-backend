using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

public class GetAttendanceListQueryHandler(
    IAttendanceListRepository repository,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public async Task<AttendanceListDto> HandleAsync(
        long scheduleId,
        CancellationToken cancellationToken = default
    )
    {
        var schedule = await AttendanceSchedule.FindAuthorizedAsync(
            scheduleId,
            repository,
            currentUser,
            cancellationToken
        );
        var list = await repository.FindByScheduleAsync(scheduleId, cancellationToken);
        return AttendanceSchedule.ToDto(schedule, list, currentUser, clock);
    }
}
