using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public record class DeleteFacilityCommand(long Id);

/// <summary>Elimina un lugar que nunca se usó.</summary>
public class DeleteFacilityCommandHandler(IFacilityRepository facilityRepository)
{
    public async Task HandleAsync(
        DeleteFacilityCommand command,
        CancellationToken cancellationToken = default
    )
    {
        var facility = await FacilityWriter.GetAsync(
            facilityRepository,
            command.Id,
            cancellationToken
        );
        if (await facilityRepository.IsUsedAsync(facility.Id, cancellationToken))
            throw new InvalidOperationException(
                $"El lugar '{facility.Name}' ya se usó; desactívalo en vez de eliminarlo."
            );

        await facilityRepository.RemoveAsync(facility, cancellationToken);
    }
}
