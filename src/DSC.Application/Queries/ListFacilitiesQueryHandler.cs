using DSC.Application.DTOs;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

/// <summary>
/// Lista las sedes activas ordenadas alfabéticamente para programar módulos.
/// </summary>
public class ListFacilitiesQueryHandler(ITrainingModuleSessionRepository sessionRepository)
{
    public async Task<IReadOnlyList<FacilityDto>> HandleAsync(
        CancellationToken cancellationToken = default
    )
    {
        var facilities = await sessionRepository.ListActiveFacilitiesAsync(cancellationToken);
        return facilities
            .Select(facility => new FacilityDto(
                facility.Id,
                facility.Code,
                facility.Name,
                facility.PhysicalAddress,
                facility.Capacity,
                facility.FacilityType?.Code,
                facility.FacilityType?.Name
            ))
            .ToArray();
    }
}
