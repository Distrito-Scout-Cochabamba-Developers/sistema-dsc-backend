using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.Services;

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

internal static class AttendanceSchedule
{
    /// <exception cref="KeyNotFoundException">404</exception>
    /// <exception cref="ResourceAccessDeniedException">403</exception>
    public static async Task<TrainingModuleSchedule> FindAuthorizedAsync(
        long scheduleId,
        IAttendanceListRepository repository,
        ICurrentUser currentUser,
        CancellationToken cancellationToken
    )
    {
        var schedule =
            await repository.FindScheduleAsync(scheduleId, cancellationToken)
            ?? throw new KeyNotFoundException("No se encontró la sesión.");
        if (!AttendanceListAccess.CanRecord(currentUser, schedule))
            throw new ResourceAccessDeniedException();
        return schedule;
    }

    public static bool IsRecordable(TrainingModuleSchedule schedule, DateOnly today) =>
        !schedule.IsEffectivelyCancelled && schedule.SessionDate <= today;

    /// <exception cref="InvalidAttendanceEntriesException">Falta la lista o algún dato de una entrada: 400.</exception>
    public static IReadOnlyList<(long EnrollmentId, bool Present)> ReadPresence(
        IReadOnlyList<AttendanceEntryDto?>? entries
    ) =>
        entries is null
            ? throw new InvalidAttendanceEntriesException("La lista de asistencia es obligatoria.")
            :
            [
                .. entries.Select(entry =>
                    entry is { EnrollmentId: { } enrollmentId, Present: { } present }
                        ? (enrollmentId, present)
                        : throw new InvalidAttendanceEntriesException(
                            "Cada entrada necesita la inscripción y si estuvo presente."
                        )
                ),
            ];

    public static AttendanceListDto ToDto(
        TrainingModuleSchedule schedule,
        AttendanceList? list,
        ICurrentUser currentUser,
        TimeProvider clock
    ) =>
        AttendanceListDto.From(
            schedule,
            list,
            canRecord: list is null && IsRecordable(schedule, clock.GetBoliviaToday()),
            canCorrect: list is not null && AttendanceListAccess.CanCorrect(currentUser)
        );
}
