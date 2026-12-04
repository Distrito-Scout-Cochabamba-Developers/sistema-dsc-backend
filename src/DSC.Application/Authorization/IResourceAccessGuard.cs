namespace DSC.Application.Authorization;

/// <summary>
/// Regla única de autorización por recurso: el dirigente dueño (por <c>personId</c>) o alguno de los
/// roles privilegiados que indique cada caso de uso.
/// </summary>
public interface IResourceAccessGuard
{
    bool CanAccess(long? ownerPersonId, params string[] privilegedRoles);

    /// <exception cref="DSC.Domain.Exceptions.ResourceAccessDeniedException">403</exception>
    void EnsureCanAccess(long? ownerPersonId, params string[] privilegedRoles);
}
