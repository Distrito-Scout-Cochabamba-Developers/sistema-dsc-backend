using DSC.Domain.Entities;

namespace DSC.Domain.Repositories;

/// <param name="IsUsed">Alguna sesión o grupo scout lo tiene asignado.</param>
public record FacilityUsage(Facility Facility, bool IsUsed);

public interface IFacilityRepository
{
    Task<IReadOnlyList<FacilityUsage>> ListAsync(
        bool includeInactive,
        CancellationToken cancellationToken = default
    );

    Task<Facility?> GetTrackedByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Busca por nombre sin distinguir mayúsculas ni tildes.</summary>
    Task<Facility?> GetByNameAsync(string name, CancellationToken cancellationToken = default);

    Task<bool> IsUsedAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Programaciones con alguna sesión en el lugar y un cupo sin límite o mayor que <paramref name="capacity"/>.
    /// </summary>
    Task<IReadOnlyList<TrainingModuleSession>> ListSessionsExceedingAsync(
        long id,
        int capacity,
        CancellationToken cancellationToken = default
    );

    Task AddAsync(Facility facility, CancellationToken cancellationToken = default);

    Task RemoveAsync(Facility facility, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
