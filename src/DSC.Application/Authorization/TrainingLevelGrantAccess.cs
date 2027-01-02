using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Authorization;

public static class TrainingLevelGrantAccess
{
    /// <returns>El usuario autenticado que registra o retira.</returns>
    /// <exception cref="ResourceAccessDeniedException">403</exception>
    public static long RequireTrainingLevelGranter(this ICurrentUser user) =>
        TrainingLevelGrantRoles.All.Any(user.IsInRole) && user.Id is long id
            ? id
            : throw new ResourceAccessDeniedException();
}
