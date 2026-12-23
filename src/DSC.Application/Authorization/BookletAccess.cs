using DSC.Application.Interfaces;
using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.Application.Authorization;

/// <summary>Quién ve un cuadernillo: su dirigente, su asesor con vínculo aceptado y la supervisión.</summary>
public class BookletAccess(IResourceAccessGuard guard, ICurrentUser currentUser)
{
    /// <exception cref="ResourceAccessDeniedException">403</exception>
    public void EnsureCanRead(Booklet booklet)
    {
        if (
            !guard.CanAccess(booklet.LeaderPersonId, [.. BookletSupervisionRoles.All])
            && !IsAcceptedAdvisor(booklet)
        )
            throw new ResourceAccessDeniedException();
    }

    private bool IsAcceptedAdvisor(Booklet booklet) =>
        currentUser.PersonId is { } personId
        && booklet.Advisories.Any(advisory =>
            advisory.Status == AdvisoryStatus.Accepted && advisory.AdvisorPersonId == personId
        );
}
