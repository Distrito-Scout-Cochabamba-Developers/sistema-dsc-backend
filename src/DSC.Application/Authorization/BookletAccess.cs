using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Exceptions;

namespace DSC.Application.Authorization;

/// <summary>Quién ve un cuadernillo: su dirigente, su asesor con vínculo aceptado, su revisor vigente y la supervisión.</summary>
public class BookletAccess(IResourceAccessGuard guard, ICurrentUser currentUser)
{
    /// <exception cref="ResourceAccessDeniedException">403</exception>
    public void EnsureCanRead(Booklet booklet)
    {
        if (!CanRead(booklet))
            throw new ResourceAccessDeniedException();
    }

    public bool CanRead(Booklet booklet) =>
        guard.CanAccess(booklet.LeaderPersonId, [.. BookletSupervisionRoles.All])
        || (
            currentUser.PersonId is { } personId
            && (booklet.IsAdvisedBy(personId) || booklet.IsReviewedBy(personId))
        );
}
