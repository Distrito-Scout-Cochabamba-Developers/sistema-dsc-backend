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

    /// <summary>Ni el dirigente ni el revisor: solo su asesor con vínculo aceptado y la supervisión.</summary>
    /// <exception cref="ResourceAccessDeniedException">403</exception>
    public void EnsureAdvisorOrSupervision(Booklet booklet)
    {
        if (currentUser.PersonId is { } personId && booklet.IsAdvisedBy(personId))
            return;
        EnsureSupervision();
    }

    /// <exception cref="ResourceAccessDeniedException">403</exception>
    public void EnsureSupervision() =>
        guard.EnsureCanAccess(null, [.. BookletSupervisionRoles.All]);

    public bool CanRead(Booklet booklet) =>
        guard.CanAccess(booklet.LeaderPersonId, [.. BookletSupervisionRoles.All])
        || (
            currentUser.PersonId is { } personId
            && (booklet.IsAdvisedBy(personId) || booklet.IsReviewedBy(personId))
        );
}
