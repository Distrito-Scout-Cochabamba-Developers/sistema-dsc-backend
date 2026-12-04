namespace DSC.Application.DTOs;

/// <summary>
/// Sede o ambiente disponible para programar sesiones de formación.
/// </summary>
public record class FacilityDto(
    long Id,
    string? Code,
    string Name,
    string? PhysicalAddress,
    short? Capacity,
    string? FacilityTypeCode,
    string? FacilityTypeName
);
