namespace DSC.Application.Authorization;

/// <summary>
/// Autorización por recurso: decide si el usuario actual puede ver o modificar un recurso de un
/// dirigente. Se permite al propio dirigente (<c>personId</c> del JWT igual al dueño) o a quien
/// tenga alguno de los roles privilegiados que indique cada caso de uso (por ejemplo
/// <c>TrainingLevelAdminRoles</c>).
/// </summary>
public interface IResourceAccessGuard
{
    /// <summary>
    /// Verdadero si el usuario autenticado es el dueño o tiene alguno de los roles. Un usuario sin
    /// <c>personId</c> nunca es dueño; un recurso sin dueño solo lo abren los roles.
    /// </summary>
    bool CanAccess(long? ownerPersonId, params string[] privilegedRoles);

    /// <summary>
    /// Igual que <see cref="CanAccess"/>, pero lanza <c>ResourceAccessDeniedException</c> (403 con
    /// <c>type</c> <c>urn:dsc:authorization:forbidden</c>) si no hay permiso.
    /// </summary>
    void EnsureCanAccess(long? ownerPersonId, params string[] privilegedRoles);
}
