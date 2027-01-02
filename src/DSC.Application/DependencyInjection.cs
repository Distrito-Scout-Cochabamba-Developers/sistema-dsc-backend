using DSC.Application.Authorization;
using DSC.Application.Commands;
using DSC.Application.Files;
using DSC.Application.Interfaces;
using DSC.Application.Notifications;
using DSC.Application.Queries;
using DSC.Application.ReviewCommission;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DSC.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<LookupSecretariatParticipantByCiQueryHandler>();
        services.AddScoped<GetPromotionCandidateQueryHandler>();
        services.AddScoped<SecretariatEnrollment>();
        services.AddScoped<ListTrainingModulesQueryHandler>();
        services.AddScoped<GetTrainingModuleByIdQueryHandler>();
        services.AddScoped<ListTrainingLinesQueryHandler>();
        services.AddScoped<ListFacilitiesQueryHandler>();
        services.AddScoped<CreateFacilityCommandHandler>();
        services.AddScoped<UpdateFacilityCommandHandler>();
        services.AddScoped<DeleteFacilityCommandHandler>();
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
        services.AddScoped<CancelCalendarEnrollmentCommandHandler>();
        services.AddScoped<CreateTrainingModuleSessionCommandHandler>();
        services.AddScoped<UpdateTrainingModuleSessionCommandHandler>();
        services.AddScoped<CancelTrainingModuleSessionCommandHandler>();
        services.AddScoped<CancelScheduleCommandHandler>();
        services.AddScoped<ModuleApprovalRecalculator>();
        services.AddScoped<LoginCommandHandler>();
        services.AddScoped<GetMyProfileQueryHandler>();
        services.AddScoped<IFileStorage, FileIntake>();
        services.AddScoped<IFileReceiver, FileIntake>();
        services.AddScoped<UploadFileCommandHandler>();
        services.AddScoped<DownloadFileQueryHandler>();
        services.AddScoped<IResourceAccessGuard, ResourceAccessGuard>();
        services.AddScoped<ListScoutGroupsQueryHandler>();
        services.AddScoped<ListBranchesQueryHandler>();
        services.AddScoped<ListScoutPositionsQueryHandler>();
        services.AddScoped<GetMyCapabilitiesQueryHandler>();
        services.AddScoped<GetMyBranchHistoryQueryHandler>();
        services.AddScoped<CreateBranchRecordCommandHandler>();
        services.AddScoped<UpdateBranchRecordCommandHandler>();
        services.AddScoped<CloseBranchRecordCommandHandler>();
        services.AddScoped<ListAttendanceSessionsQueryHandler>();
        services.AddScoped<GetAttendanceListQueryHandler>();
        services.AddScoped<GetAttendanceCorrectionsQueryHandler>();
        services.AddScoped<RecordAttendanceListCommandHandler>();
        services.AddScoped<CorrectAttendanceListCommandHandler>();
        services.AddScoped<RegisterPriorModuleCommandHandler>();
        services.AddScoped<SearchTrainingHistoryLeadersQueryHandler>();
        services.AddSingleton(sp =>
            PriorModuleCertificate.Purpose(sp.GetRequiredService<IServiceScopeFactory>())
        );
        services.AddScoped<LeaderTrainingLevelsQuery>();
        services.AddScoped<RegisterTrainingLevelCommandHandler>();
        services.AddSingleton(sp =>
            TrainingLevelCertificate.Purpose(sp.GetRequiredService<IServiceScopeFactory>())
        );
        services.AddScoped<GetLeaderTrainingLevelsQueryHandler>();
        services.AddScoped<WithdrawTrainingLevelCommandHandler>();
        services.AddScoped<GetTrainingAdvisorEligibilityQueryHandler>();
        services.AddScoped<GetTrainingHistoryQueryHandler>();
        services.AddScoped<ListEligibleTrainingAdvisorsQueryHandler>();

        services.AddScoped<BookletAccess>();
        services.AddScoped<BookletStartQuery>();
        services.AddScoped<BookletDtoFactory>();
        services.AddScoped<GetMyBookletsQueryHandler>();
        services.AddScoped<GetBookletQueryHandler>();
        services.AddScoped<GetBookletTrackingQueryHandler>();
        services.AddScoped<GetBookletDetailQueryHandler>();
        services.AddScoped<StartBookletCommandHandler>();
        services.AddScoped<AdvisoryRequester>();
        services.AddScoped<RequestAdvisoryCommandHandler>();
        services.AddScoped<AdvisoryTransition>();
        services.AddScoped<AcceptAdvisoryCommandHandler>();
        services.AddScoped<RejectAdvisoryCommandHandler>();
        services.AddScoped<TerminateAdvisoryCommandHandler>();
        services.AddScoped<ListMyAdvisoriesQueryHandler>();
        services.AddScoped<ListAdvisoriesQueryHandler>();

        services.AddScoped<LeaderBranchResolver>();
        services.AddScoped<FirstSubmissionStep>();
        services.AddScoped<ThirdSubmissionStep>();
        services.AddScoped<SubmissionFileIntake>();
        services.AddScoped<MakeSubmissionCommandHandler>();
        services.AddScoped<ModuleCheckQuery>();
        services.AddScoped<GetPresentableModulesQueryHandler>();
        services.AddScoped<ReportIncorrectBranchCommandHandler>();
        services.AddScoped<WithdrawIncorrectBranchCommandHandler>();
        services.AddScoped<CurrentBranchChange>();
        services.AddScoped<ReviewSubmissionCommandHandler>();
        services.AddScoped<ListSubmissionsQueryHandler>();
        services.AddScoped<IReviewerAssigner, ReviewerAssigner>();
        services.AddScoped<ListMyReviewAssignmentsQueryHandler>();
        services.AddScoped<AcceptReviewAssignmentCommandHandler>();
        services.AddScoped<ListReviewerCandidatesQueryHandler>();
        services.AddScoped<AssignReviewerCommandHandler>();
        services.AddScoped<MarkBookletNotApprovedCommandHandler>();
        services.AddScoped<ListPendingConfirmationsQueryHandler>();
        services.AddScoped<ConfirmLevelsCommandHandler>();
        services.AddScoped<RejectReviewAssignmentCommandHandler>();
        foreach (var kind in SubmissionFiles.Kinds)
            services.AddSingleton(sp =>
                SubmissionFiles.PurposeOf(kind, sp.GetRequiredService<IServiceScopeFactory>())
            );

        services.AddScoped<INotificationPublisher, NotificationPublisher>();
        services.AddScoped<IDailyAlertRule, KeyDateRemindersRule>();
        services.AddScoped<IDailyAlertRule, ReviewOverdueRule>();
        services.AddScoped<ListMyNotificationsQueryHandler>();
        services.AddScoped<CountMyUnreadNotificationsQueryHandler>();
        services.AddScoped<MarkNotificationAsReadCommandHandler>();

        services.AddScoped<ListReviewCommissionMembersQueryHandler>();
        services.AddScoped<ListReviewCommissionCandidatesQueryHandler>();
        services.AddScoped<InviteToReviewCommissionCommandHandler>();
        services.AddScoped<ListMyReviewCommissionInvitationsQueryHandler>();
        services.AddScoped<AcceptReviewCommissionInvitationCommandHandler>();
        services.AddScoped<RejectReviewCommissionInvitationCommandHandler>();
        services.AddScoped<RemoveReviewCommissionMemberCommandHandler>();
        services.AddScoped<IDailyAlertRule, ExpireReviewCommissionInvitationsRule>();

        // Propósitos de archivo: cada historia añade el suyo con services.AddFilePurpose(...).
        services.TryAddSingleton<IFilePurposeRegistry>(sp => new FilePurposeRegistry(
            sp.GetServices<FilePurpose>()
        ));

        return services;
    }
}
