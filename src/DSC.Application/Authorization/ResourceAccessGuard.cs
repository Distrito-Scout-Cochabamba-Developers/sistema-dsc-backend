using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Authorization;

public sealed class ResourceAccessGuard(ICurrentUser currentUser) : IResourceAccessGuard
{
    public bool CanAccess(long? ownerPersonId, params string[] privilegedRoles)
    {
        if (!currentUser.IsAuthenticated)
            return false;

        if (ownerPersonId is not null && currentUser.PersonId == ownerPersonId)
            return true;

        return currentUser.Roles.Any(role =>
            privilegedRoles.Contains(role, StringComparer.Ordinal)
        );
    }

    public void EnsureCanAccess(long? ownerPersonId, params string[] privilegedRoles)
    {
        if (!CanAccess(ownerPersonId, privilegedRoles))
            throw new ResourceAccessDeniedException();
    }
}
