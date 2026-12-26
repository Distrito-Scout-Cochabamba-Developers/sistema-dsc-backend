using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public record class UpdateTrainingModuleSessionCommand(
    long SessionId,
    WriteTrainingModuleSessionDto Body
);

public class UpdateTrainingModuleSessionCommandHandler(
    ITrainingModuleSessionRepository sessionRepository,
    TimeProvider? timeProvider = null,
    IUnitOfWork? unitOfWork = null
)
{
    public async Task<AdminModuleSessionDto> HandleAsync(
        UpdateTrainingModuleSessionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        if (unitOfWork is not null)
            return await unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    await sessionRepository.LockProgrammingAsync(command.SessionId, token);
                    return await UpdateAsync(command, token);
                },
                cancellationToken
            );
        return await UpdateAsync(command, cancellationToken);
    }

    private async Task<AdminModuleSessionDto> UpdateAsync(
        UpdateTrainingModuleSessionCommand command,
        CancellationToken cancellationToken
    )
    {
        var clock = timeProvider ?? TimeProvider.System;
        var nowUtc = clock.GetUtcNow();

        var session =
            await sessionRepository.GetByIdForEditAsync(command.SessionId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"No se encontró ninguna programación con el id '{command.SessionId}'."
            );

        var blocks = command.Body.Schedules ?? [];
        var schedules = blocks.Select(TrainingModuleSessionWriter.ToDetails).ToList();
        var edit = session.PlanEdit(
            new ProgrammingEditRequest(
                schedules,
                command.Body.HasCapacity,
                command.Body.Capacity,
                command.Body.IsRegistrationOpen
            ),
            await TrainingModuleSessionWriter.LoadFacilitiesAsync(
                sessionRepository,
                schedules,
                cancellationToken
            ),
            nowUtc
        );
        var effects = edit.Apply(
            await TrainingModuleSessionWriter.ResolveInstructorsAsync(
                sessionRepository,
                blocks,
                command.Body.Instructor,
                cancellationToken
            ),
            await sessionRepository.HasRecordedAttendanceAsync(session.Id, cancellationToken)
        );
        await sessionRepository.SaveEditAsync(effects, cancellationToken);

        var reloaded =
            await sessionRepository.GetByIdForCalendarAsync(session.Id, cancellationToken)
            ?? throw new InvalidOperationException(
                "La programación se actualizó pero no se pudo recargar."
            );

        var releasedPersonIds = effects
            .ReleasedEnrollments.Select(item => item.PersonId)
            .ToHashSet();
        return AdminSessionMapping.ToDto(reloaded, nowUtc) with
        {
            CancelledEnrollments =
            [
                .. reloaded
                    .Schedules.Select(item => item.Instructor?.Person)
                    .OfType<Person>()
                    .Where(person => releasedPersonIds.Contains(person.Id))
                    .Select(person => person.FullName)
                    .Distinct(),
            ],
        };
    }
}
