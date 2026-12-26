using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;
using DSC.Domain.Repositories;
using DSC.Domain.ValueObjects;

namespace DSC.Application.Queries;

/// <summary>Lo común a consultar, anotar y corregir la lista de una sesión.</summary>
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

    public static AttendanceRecordingBlock? GetRecordingBlock(
        TrainingModuleSchedule schedule,
        ICurrentUser currentUser,
        DateTimeOffset utcNow
    ) =>
        schedule.GetAttendanceRecordingBlock(
            utcNow,
            closesWithProgramming: !AttendanceListAccess.HasRegistrationRole(currentUser)
        );

    /// <exception cref="InvalidOperationException">No se puede anotar en este momento: 409.</exception>
    public static void EnsureRecordable(
        TrainingModuleSchedule schedule,
        ICurrentUser currentUser,
        DateTimeOffset utcNow
    )
    {
        switch (GetRecordingBlock(schedule, currentUser, utcNow))
        {
            case AttendanceRecordingBlock.Cancelled:
                throw new AttendanceSessionCancelledException();
            case AttendanceRecordingBlock.NotStarted:
                throw new AttendanceSessionNotStartedException();
            case AttendanceRecordingBlock.Closed:
                throw new AttendanceRecordingClosedException();
        }
    }

    /// <exception cref="InvalidAttendanceEntriesException">Falta la lista o algún dato de una entrada: 400.</exception>
    public static IReadOnlyList<EnrollmentPresence> ReadPresence(
        IReadOnlyList<AttendanceEntryDto?>? entries
    ) =>
        entries is null
            ? throw new InvalidAttendanceEntriesException("La lista de asistencia es obligatoria.")
            :
            [
                .. entries.Select(entry =>
                    entry is { EnrollmentId: { } enrollmentId, Present: { } present }
                        ? new EnrollmentPresence(enrollmentId, present)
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
            list is null ? GetRecordingBlock(schedule, currentUser, clock.GetUtcNow()) : null,
            canCorrect: list is not null && AttendanceListAccess.CanCorrect(currentUser)
        );
}
