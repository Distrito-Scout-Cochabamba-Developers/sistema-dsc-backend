using DSC.Application.DTOs;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public record class UpdateFacilityCommand(long Id, WriteFacilityDto Body);

/// <summary>Edita, desactiva o reactiva un lugar. Las programaciones existentes conservan su cupo.</summary>
public class UpdateFacilityCommandHandler(
    IFacilityRepository facilityRepository,
    TimeProvider timeProvider
)
{
    public async Task<UpdatedFacilityDto> HandleAsync(
        UpdateFacilityCommand command,
        CancellationToken cancellationToken = default
    )
    {
        var facility = await FacilityWriter.GetAsync(
            facilityRepository,
            command.Id,
            cancellationToken
        );
        var (name, capacity) = await FacilityWriter.ValidateAsync(
            facilityRepository,
            command.Body,
            facility.Id,
            cancellationToken
        );

        var capacityChanged = facility.Capacity != capacity;
        facility.Name = name;
        facility.Capacity = capacity;
        facility.IsActive = command.Body.IsActive ?? facility.IsActive;
        await facilityRepository.SaveChangesAsync(cancellationToken);

        return new UpdatedFacilityDto(
            facility.Id,
            facility.Name,
            facility.Capacity,
            facility.IsActive,
            await facilityRepository.IsUsedAsync(facility.Id, cancellationToken),
            capacityChanged && capacity is short limit
                ? await ListExceedingAsync(facility.Id, limit, cancellationToken)
                : []
        );
    }

    private async Task<IReadOnlyList<ExceedingSessionDto>> ListExceedingAsync(
        long facilityId,
        short capacity,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var sessions = await facilityRepository.ListSessionsExceedingAsync(
            facilityId,
            capacity,
            cancellationToken
        );
        return
        [
            .. sessions
                .Where(session =>
                    session.CanEditAt(now)
                    && session.Schedules.Any(block =>
                        block.FacilityId == facilityId && !block.IsCancelled
                    )
                )
                .Select(session => new ExceedingSessionDto(
                    session.Id,
                    session.TrainingModule.Name,
                    session
                        .Schedules.Where(block => !block.IsCancelled)
                        .Min(block =>
                            CalendarSessionMapping.At(block.SessionDate, block.StartTime)
                        ),
                    session.Capacity
                ))
                .OrderBy(session => session.StartsAt),
        ];
    }
}
