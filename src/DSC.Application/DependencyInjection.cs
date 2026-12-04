using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.Interfaces;
using DSC.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace DSC.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<LookupLeaderByCiQueryHandler>();
        services.AddScoped<LookupSecretariatParticipantByCiQueryHandler>();
        services.AddScoped<SecretariatEnrollment>();
        services.AddScoped<ListTrainingModulesQueryHandler>();
        services.AddScoped<GetTrainingModuleByIdQueryHandler>();
        services.AddScoped<ListTrainingLinesQueryHandler>();
        services.AddScoped<ListFacilitiesQueryHandler>();
        services.AddScoped<ListTrainingLevelsQueryHandler>();
        services.AddScoped<GetTrainingLevelRequirementsQueryHandler>();
        services.AddScoped<ConfigureTrainingLevelRequirementsCommandHandler>();
        services.AddScoped<CreateTrainingModuleCommandHandler>();
        services.AddScoped<UpdateTrainingModuleCommandHandler>();
        services.AddScoped<DeleteTrainingModuleCommandHandler>();
        services.AddScoped<ListCalendarSessionsQueryHandler>();
        services.AddScoped<ListAdminModuleSessionsQueryHandler>();
        services.AddScoped<SearchInternalInstructorsQueryHandler>();
        services.AddScoped<EnrollParticipantInSessionCommandHandler>();
        services.AddScoped<EnrollNewRoverFromSecretariatCommandHandler>();
        services.AddScoped<EnrollInCalendarSessionCommandHandler>();
        services.AddScoped<CreateTrainingModuleSessionCommandHandler>();
        services.AddScoped<UpdateTrainingModuleSessionCommandHandler>();
        services.AddScoped<CancelTrainingModuleSessionCommandHandler>();
        services.AddScoped<ExpandTrainingModuleSessionCapacityCommandHandler>();
        services.AddScoped<RegisterDigitalAttendanceCommandHandler>();
        services.AddScoped<LoginCommandHandler>();
        services.AddScoped<IResourceAccessGuard, ResourceAccessGuard>();

        return services;
    }
}
