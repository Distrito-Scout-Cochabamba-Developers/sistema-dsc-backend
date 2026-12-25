using DSC.Application.DTOs;
using DSC.Domain.Entities;
using DSC.Domain.Repositories;

namespace DSC.Application.Commands;

public class CreateFacilityCommandHandler(IFacilityRepository facilityRepository)
{
    public async Task<FacilityDto> HandleAsync(
        WriteFacilityDto body,
        CancellationToken cancellationToken = default
    )
    {
        var (name, capacity) = await FacilityWriter.ValidateAsync(
            facilityRepository,
            body,
            currentId: null,
            cancellationToken
        );
        var facility = new Facility { Name = name, Capacity = capacity };
        await facilityRepository.AddAsync(facility, cancellationToken);
        return new FacilityDto(
            facility.Id,
            facility.Name,
            facility.Capacity,
            facility.IsActive,
            IsUsed: false
        );
    }
}
