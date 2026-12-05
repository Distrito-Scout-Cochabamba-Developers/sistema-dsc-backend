using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class CorrectAttendanceListCommandHandler(
    IAttendanceListRepository repository,
    ICurrentUser currentUser,
    TimeProvider clock
)
{
    public async Task<AttendanceListDto> HandleAsync(
        long scheduleId,
        CorrectAttendanceListDto? request,
        CancellationToken cancellationToken = default
    )
    {
        if (!AttendanceListAccess.CanCorrect(currentUser))
            throw new ResourceAccessDeniedException();
        var userId = currentUser.Id ?? throw new ResourceAccessDeniedException();
        var schedule =
            await repository.FindScheduleAsync(scheduleId, cancellationToken)
            ?? throw new KeyNotFoundException("No se encontró la sesión.");
        if (request?.Entries is not { } entries || request.Reason?.Length > 255)
            throw new InvalidAttendanceEntriesException("Las entradas o el motivo no son válidos.");
        var presence = entries
            .Select(entry =>
                entry is { EnrollmentId: { } id, Present: { } present }
                    ? (EnrollmentId: id, Present: present)
                    : throw new InvalidAttendanceEntriesException(
                        "Cada entrada necesita la inscripción y si estuvo presente."
                    )
            )
            .ToList();
        if (presence.Select(x => x.EnrollmentId).Distinct().Count() != presence.Count)
            throw new InvalidAttendanceEntriesException("Hay inscripciones duplicadas.");
        await repository.CorrectAsync(
            schedule.TrainingModuleSessionId,
            scheduleId,
            presence,
            request.Reason,
            userId,
            clock.GetUtcNow().UtcDateTime,
            cancellationToken
        );
        var list = await repository.FindByScheduleAsync(scheduleId, cancellationToken);
        return AttendanceSchedule.ToDto(schedule, list, currentUser, clock);
    }
}
