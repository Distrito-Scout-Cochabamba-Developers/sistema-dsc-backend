using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.Application.Authorization;

internal static class TrainingManagerAccess
{
    public static long RequireTrainingManager(this ICurrentUser user) =>
        user.IsInRole(SystemRoles.DistrictTrainingManager) && user.PersonId is long id
            ? id
            : throw new ResourceAccessDeniedException();
}
