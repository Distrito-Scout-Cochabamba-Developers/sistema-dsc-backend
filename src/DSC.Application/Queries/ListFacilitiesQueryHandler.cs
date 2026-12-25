using DSC.Application.DTOs;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

/// <summary>Lista los lugares por nombre; por defecto, solo los activos.</summary>
public class ListFacilitiesQueryHandler(IFacilityRepository facilityRepository)
{
    public async Task<IReadOnlyList<FacilityDto>> HandleAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default
    )
    {
        var facilities = await facilityRepository.ListAsync(includeInactive, cancellationToken);
        return
        [
            .. facilities.Select(item => new FacilityDto(
                item.Facility.Id,
                item.Facility.Name,
                item.Facility.Capacity,
                item.Facility.IsActive,
                item.IsUsed
            )),
        ];
    }
}
