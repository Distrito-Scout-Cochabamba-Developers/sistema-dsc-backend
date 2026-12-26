using DSC.Application.Authorization;
using DSC.Application.DTOs;
using DSC.Application.Interfaces;
using DSC.Domain.Repositories;

namespace DSC.Application.Queries;

/// <summary>
/// Qué páginas conciernen al usuario más allá de sus roles. Quien ya tiene contenido en una la conserva
/// aunque pierda la condición que se lo dio.
/// </summary>
public class GetMyCapabilitiesQueryHandler(
    IEligibleTrainingAdvisorQuery eligibleAdvisors,
    IAdvisoryRepository advisories,
    IReviewCommissionRepository commission,
    IReviewAssignmentRepository assignments,
    IAttendanceListRepository attendance,
    ICurrentUser currentUser
)
{
    public async Task<MyCapabilitiesDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        var hasRegistrationRole = AttendanceListAccess.HasRegistrationRole(currentUser);
        if (currentUser.PersonId is not { } personId)
            return new MyCapabilitiesDto(false, false, hasRegistrationRole);

        return new MyCapabilitiesDto(
            CanAdvise: await eligibleAdvisors.IsEligibleAsync(personId, cancellationToken)
                || await advisories.ExistsForAdvisorAsync(personId, cancellationToken),
            CanReview: await commission.IsMemberAsync(personId, cancellationToken)
                || await assignments.ExistsForReviewerAsync(personId, cancellationToken),
            CanTakeAttendance: hasRegistrationRole
                || await attendance.HasInstructedSchedulesAsync(personId, cancellationToken)
        );
    }
}
