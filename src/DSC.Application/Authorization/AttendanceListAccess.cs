using DSC.Application.Interfaces;
using DSC.Domain.Entities;

namespace DSC.Application.Authorization;

/// <summary>
/// Anotan la lista la Secretaría Distrital, el Coordinador de Adultos en el Escultismo y el Disertante de la
/// sesión.
/// </summary>
public static class AttendanceListAccess
{
    public static bool HasRegistrationRole(ICurrentUser user) =>
        user.IsInRole(AttendanceRegistrationRoles.DistrictSecretary)
        || user.IsInRole(AttendanceRegistrationRoles.AdultResourcesCoordinator);

    public static bool IsInstructor(TrainingModuleSchedule schedule, long? personId) =>
        personId is not null && schedule.Instructor?.PersonId == personId;

    public static bool CanRecord(ICurrentUser user, TrainingModuleSchedule schedule) =>
        HasRegistrationRole(user) || IsInstructor(schedule, user.PersonId);

    public static bool CanCorrect(ICurrentUser user) =>
        user.IsInRole(AttendanceCorrectionRoles.DistrictSecretary);
}
