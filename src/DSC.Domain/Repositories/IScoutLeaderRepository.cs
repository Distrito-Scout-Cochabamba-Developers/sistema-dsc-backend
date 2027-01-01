using DSC.Domain.Entities;
using DSC.Domain.ValueObjects;

namespace DSC.Domain.Repositories;

/// <summary>
/// Contrato de persistencia y consulta para personas y dirigentes scouts.
/// </summary>
public interface IScoutLeaderRepository
{
    Task<IReadOnlyList<Person>> FindByCiAsync(
        string ciNumber,
        string? extension,
        CancellationToken cancellationToken
    );

    /// <summary>Complementos (nulo = sin complemento) de las personas que ya tienen ese número de Carnet de Identidad.</summary>
    Task<IReadOnlyList<string?>> ExtensionsOfCiAsync(
        string ciNumber,
        CancellationToken cancellationToken
    );
    Task<Person?> GetByIdAsync(long id, CancellationToken cancellationToken);
    Task<bool> LeaderExistsAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    /// Bloquea la fila del dirigente (<c>FOR UPDATE</c>) hasta el fin de la transacción. Se toma antes que
    /// cualquier cuadernillo. No falla si la persona no es dirigente.
    /// </summary>
    Task LockLeaderAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Serializa altas por número de Carnet de Identidad.</summary>
    Task LockCiAsync(string ciNumber, CancellationToken cancellationToken);

    /// <summary>Identificador del celular según el catálogo.</summary>
    Task<short> CellphoneTypeIdAsync(CancellationToken cancellationToken);

    /// <summary>Bloquea la persona y sus participaciones elegibles durante el alta.</summary>
    Task<bool> LockRoverParticipationsAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Completa el perfil del titular sin reemplazar su identidad ni su historial.</summary>
    Task CompleteLeaderAsync(
        long personId,
        LeaderProfile profile,
        CancellationToken cancellationToken
    );

    Task<Person> CreateSecretariatLeaderAsync(
        string ci,
        string? extension,
        LeaderProfile profile,
        CancellationToken cancellationToken
    );
}
