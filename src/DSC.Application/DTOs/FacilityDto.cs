namespace DSC.Application.DTOs;

/// <summary>Lugar donde se realizan sesiones presenciales.</summary>
/// <param name="Capacity">Personas que caben; null si no limita el cupo.</param>
/// <param name="IsUsed">Si ya se usó, solo puede desactivarse.</param>
public record class FacilityDto(long Id, string Name, short? Capacity, bool IsActive, bool IsUsed);

/// <summary>Programación vigente cuyo cupo supera la capacidad de uno de sus lugares.</summary>
/// <param name="Capacity">Cupo de la programación; null si no tiene límite.</param>
public record class ExceedingSessionDto(
    long Id,
    string ModuleName,
    DateTimeOffset StartsAt,
    int? Capacity
);

/// <param name="ExceedingSessions">Programaciones vigentes que superan la nueva capacidad; no cambian.</param>
public record class UpdatedFacilityDto(
    long Id,
    string Name,
    short? Capacity,
    bool IsActive,
    bool IsUsed,
    IReadOnlyList<ExceedingSessionDto> ExceedingSessions
) : FacilityDto(Id, Name, Capacity, IsActive, IsUsed);

/// <summary>Alta o edición de un lugar.</summary>
/// <param name="IsActive">Al editar, null conserva el estado; al crear se ignora.</param>
public record class WriteFacilityDto(string Name = "", int? Capacity = null, bool? IsActive = null);
