using DSC.Application.Files;
using DSC.Application.Interfaces;
using DSC.Domain.Enums;
using DSC.Domain.Repositories;
using DSC.Infrastructure.Files;
using DSC.Infrastructure.Persistence;
using DSC.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DSC.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string connectionString = ""
    )
    {
        services.AddDbContext<ScoutDbContext>(options =>
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                options.UseInMemoryDatabase("DscInMemoryDb");
            }
            else
            {
                options.UseNpgsql(
                    connectionString,
                    npgsqlOptions =>
                    {
                        npgsqlOptions.MapEnum<GenderType>("gender_type");
                        npgsqlOptions.MigrationsAssembly(typeof(ScoutDbContext).Assembly.FullName);
                        npgsqlOptions.EnableRetryOnFailure(
                            maxRetryCount: 3,
                            maxRetryDelay: TimeSpan.FromSeconds(5),
                            errorCodesToAdd: null
                        );
                    }
                );
            }
        });

        services.AddScoped<IScoutLeaderRepository, ScoutLeaderRepository>();
        services.AddScoped<IRoverRegistrationRepository, RoverRegistrationRepository>();
        services.AddScoped<ITrainingModuleRepository, TrainingModuleRepository>();
        services.AddScoped<ITrainingModuleSessionRepository, TrainingModuleSessionRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ITrainingLineRepository, TrainingLineRepository>();
        services.AddScoped<ITrainingLevelRepository, TrainingLevelRepository>();
        services.AddScoped<IModuleAttendanceRepository, ModuleAttendanceRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IOrganizationCatalogRepository, OrganizationCatalogRepository>();
        services.AddScoped<IBranchHistoryRepository, BranchHistoryRepository>();
        services.AddScoped<IAttendanceListRepository, AttendanceListRepository>();
        services.AddScoped<ILeaderBranchQuery, LeaderBranchQuery>();
        services.AddScoped<IPriorModuleRecordRepository, PriorModuleRecordRepository>();
        services.AddScoped<IReviewCommissionRepository, ReviewCommissionRepository>();
        services.AddScoped<ILeaderSearchQuery, LeaderSearchQuery>();
        services.AddScoped<ILeaderTrainingLevelRepository, LeaderTrainingLevelRepository>();
        services.AddScoped<ITrainingHistoryReadModel, TrainingHistoryReadModel>();
        services.AddScoped<IApprovedModulesQuery, ApprovedModulesQuery>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IBookletRepository, BookletRepository>();
        services.AddScoped<ISubmissionRepository, SubmissionRepository>();
        services.AddScoped<IAdvisoryRepository, AdvisoryRepository>();
        services.AddScoped<IReviewAssignmentRepository, ReviewAssignmentRepository>();
        services.AddScoped<IReviewerCandidateQuery, ReviewerCandidateQuery>();
        services.AddScoped<IPendingConfirmationQuery, PendingConfirmationQuery>();
        services.AddScoped<IRoleHolderQuery, RoleHolderQuery>();
        services.AddScoped<IEligibleTrainingAdvisorQuery, EligibleTrainingAdvisorQuery>();
        services.AddScoped<IBookletKeyDatesQuery, BookletKeyDatesQuery>();
        services.AddScoped<IBookletTrackingQuery, BookletTrackingQuery>();
        services.AddScoped<IBookletReviewAssignmentsQuery, BookletReviewAssignmentsQuery>();
        services.AddScoped<IReviewCommissionCandidateQuery, ReviewCommissionCandidateQuery>();
        services.AddScoped<IPasswordHasher, BCryptPasswordHasher>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<AccountActivation>();
        services.AddScoped<IAccountActivation>(sp => sp.GetRequiredService<AccountActivation>());
        services.AddScoped<IAccountInvitationRepository, AccountInvitationRepository>();
        services.AddScoped<IAccountInvitationMailer, SmtpAccountInvitationMailer>();
        services.AddScoped<AccountInvitationDelivery>();
        services.AddScoped<IAccountInvitationDelivery>(sp =>
            sp.GetRequiredService<AccountInvitationDelivery>()
        );
        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();

        services.TryAddSingleton(sp =>
            KeyDateOptions.From(sp.GetRequiredService<IConfiguration>())
        );
        services.TryAddSingleton(sp =>
            ReviewCommissionOptionsLoader.From(sp.GetService<IConfiguration>())
        );

        // Almacenamiento de archivos en disco (sección FileStorage); se valida al resolver IFileStorage.
        services.TryAddSingleton(sp =>
            FileStorageOptions.From(sp.GetRequiredService<IConfiguration>())
        );
        services.TryAddSingleton(sp => new FileIntakeOptions(
            sp.GetRequiredService<FileStorageOptions>().MaxFileSizeBytes
        ));
        services.AddScoped<IFileAssetRepository, FileAssetRepository>();
        services.AddSingleton<IFileContentStore, DiskFileContentStore>();

        return services;
    }
}
