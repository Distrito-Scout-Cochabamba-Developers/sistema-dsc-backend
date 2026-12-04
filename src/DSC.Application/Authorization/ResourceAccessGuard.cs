using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Authorization;

public sealed class ResourceAccessGuard(ICurrentUser currentUser) : IResourceAccessGuard
{
    public bool CanAccess(long? ownerPersonId, params string[] privilegedRoles) =>
        currentUser.IsAuthenticated
        && (
            (ownerPersonId is not null && currentUser.PersonId == ownerPersonId)
            || privilegedRoles.Any(currentUser.IsInRole)
        );

    public void EnsureCanAccess(long? ownerPersonId, params string[] privilegedRoles)
    {
        if (!CanAccess(ownerPersonId, privilegedRoles))
            throw new ResourceAccessDeniedException();
    }
}
