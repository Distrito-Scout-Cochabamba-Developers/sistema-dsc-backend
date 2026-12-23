using DSC.Api.BackgroundJobs;
using DSC.Api.Conventions;
using DSC.Application.Interfaces;

namespace DSC.Api;

public static class DependencyInjection
{
    public static IServiceCollection AddApi(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<FileUploadLimitsFilter>();
        services.AddScoped<MultiFileUploadLimitsFilter>();

        return services;
    }

    /// <summary>Proceso diario de alertas. Va aparte de AddApi para que los hosts de prueba no lo arranquen.</summary>
    public static IServiceCollection AddDailyAlerts(this IServiceCollection services)
    {
        services.AddSingleton(sp =>
            ActivatorUtilities.CreateInstance<DailyAlertRunner>(sp, services)
        );
        services.AddHostedService<DailyAlertService>();

        return services;
    }
}
