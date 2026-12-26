using DSC.Domain.Exceptions;

namespace DSC.Domain.Entities;

/// <summary>Lugares elegidos para una programación y el cupo que admite el más pequeño.</summary>
public sealed class ProgrammingPlaces
{
    private readonly Dictionary<long, Facility> facilities = [];

    private ProgrammingPlaces() { }

    public IReadOnlyCollection<long> FacilityIds => facilities.Keys;

    /// <summary>Capacidad del lugar más pequeño; null si ninguno tiene tope.</summary>
    public int? CapacityLimit => facilities.Values.Min(facility => facility.Capacity);

    /// <param name="found">Lugares registrados, por id.</param>
    /// <param name="currentIds">Lugares que la programación ya tenía: se conservan aunque estén desactivados.</param>
    /// <exception cref="KeyNotFoundException">Un lugar elegido no existe: 404.</exception>
    public static ProgrammingPlaces Resolve(
        IEnumerable<ScheduleDetails> schedules,
        IReadOnlyDictionary<long, Facility> found,
        IReadOnlySet<long> currentIds
    )
    {
        var places = new ProgrammingPlaces();
        foreach (var id in schedules.Select(details => details.FacilityId).OfType<long>())
        {
            if (!found.TryGetValue(id, out var facility))
                throw new KeyNotFoundException($"No se encontró el lugar con el id '{id}'.");
            if (!facility.IsActive && !currentIds.Contains(id))
                throw new RequestValidationException(
                    $"El lugar '{facility.Name}' está desactivado. Elige otro."
                );
            places.facilities[id] = facility;
        }
        return places;
    }

    public void EnsureFits(int? capacity)
    {
        if (CapacityLimit is int limit && (capacity is null || capacity > limit))
            throw new RequestValidationException(
                $"El cupo no puede superar la capacidad del lugar ({limit} personas)."
            );
    }
}
