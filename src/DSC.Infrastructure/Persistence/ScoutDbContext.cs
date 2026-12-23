using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.ValueObjects;
using DSC.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;

namespace DSC.Infrastructure.Persistence;

/// <summary>
/// Contexto principal de Entity Framework Core para la base de datos del Distrito Scout Cochabamba.
/// </summary>
public class ScoutDbContext(DbContextOptions<ScoutDbContext> options) : DbContext(options)
{
    // 1. Archivos y Almacenamiento
    public DbSet<FileAsset> Files => Set<FileAsset>();

    // 2. Mecanismos de Contacto y Ubicaciones
    public DbSet<ContactMechanismType> ContactMechanismTypes => Set<ContactMechanismType>();
    public DbSet<ContactPurposeType> ContactPurposeTypes => Set<ContactPurposeType>();
    public DbSet<FacilityType> FacilityTypes => Set<FacilityType>();
    public DbSet<Facility> Facilities => Set<Facility>();

    // 3. Estructura Organizacional y Parties
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<ScoutGroup> ScoutGroups => Set<ScoutGroup>();
    public DbSet<ScoutGroupContactMechanism> ScoutGroupContactMechanisms =>
        Set<ScoutGroupContactMechanism>();
    public DbSet<ScoutPosition> ScoutPositions => Set<ScoutPosition>();
    public DbSet<PersonStatus> PersonStatuses => Set<PersonStatus>();
    public DbSet<Person> Persons => Set<Person>();
    public DbSet<PersonContactMechanism> PersonContactMechanisms => Set<PersonContactMechanism>();
    public DbSet<ScoutAffiliation> ScoutAffiliations => Set<ScoutAffiliation>();

    // 4. Identidad Digital y Autorización
    public DbSet<UserStatus> UserStatuses => Set<UserStatus>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<AccountInvitation> AccountInvitations => Set<AccountInvitation>();

    // 5. Catálogo de módulos Curricular y Plantillas Maestras
    public DbSet<TrainingLine> TrainingLines => Set<TrainingLine>();
    public DbSet<TrainingLevel> TrainingLevels => Set<TrainingLevel>();
    public DbSet<TrainingLevelRequirement> TrainingLevelRequirements =>
        Set<TrainingLevelRequirement>();
    public DbSet<TrainingLevelMandatoryModule> TrainingLevelMandatoryModules =>
        Set<TrainingLevelMandatoryModule>();
    public DbSet<TrainingModule> TrainingModules => Set<TrainingModule>();
    public DbSet<TrainingModuleLine> TrainingModuleLines => Set<TrainingModuleLine>();
    public DbSet<TrainingModuleLessonPlanTemplate> TrainingModuleLessonPlanTemplates =>
        Set<TrainingModuleLessonPlanTemplate>();
    public DbSet<TrainingModuleLessonPlanTemplateActivity> TrainingModuleLessonPlanTemplateActivities =>
        Set<TrainingModuleLessonPlanTemplateActivity>();

    // 6. Programaciones, Sesiones y Trazabilidad de Estados
    public DbSet<TrainingModuleSessionStatus> TrainingModuleSessionStatuses =>
        Set<TrainingModuleSessionStatus>();
    public DbSet<TrainingModuleSession> TrainingModuleSessions => Set<TrainingModuleSession>();
    public DbSet<TrainingModuleSessionStatusHistory> TrainingModuleSessionStatusHistories =>
        Set<TrainingModuleSessionStatusHistory>();
    public DbSet<TrainingModuleSchedule> TrainingModuleSchedules => Set<TrainingModuleSchedule>();
    public DbSet<TrainingModuleInstructor> TrainingModuleInstructors =>
        Set<TrainingModuleInstructor>();

    // 7. Planificación Específica de la Sesión
    public DbSet<TrainingModuleLessonPlan> TrainingModuleLessonPlans =>
        Set<TrainingModuleLessonPlan>();
    public DbSet<TrainingModuleLessonPlanActivity> TrainingModuleLessonPlanActivities =>
        Set<TrainingModuleLessonPlanActivity>();

    // 8. Asistencia y Evaluaciones
    public DbSet<EnrollmentSource> EnrollmentSources => Set<EnrollmentSource>();
    public DbSet<TrainingModuleEnrollment> TrainingModuleEnrollments =>
        Set<TrainingModuleEnrollment>();
    public DbSet<EvaluatorType> EvaluatorTypes => Set<EvaluatorType>();
    public DbSet<EvaluationCriterion> EvaluationCriteria => Set<EvaluationCriterion>();
    public DbSet<TrainingModuleEvaluation> TrainingModuleEvaluations =>
        Set<TrainingModuleEvaluation>();
    public DbSet<TrainingModuleEvaluationDetail> TrainingModuleEvaluationDetails =>
        Set<TrainingModuleEvaluationDetail>();

    // 9. Perfil del Dirigente y Kárdex
    public DbSet<ScoutLeader> ScoutLeaders => Set<ScoutLeader>();
    public DbSet<ScoutLeaderTrainingLevel> ScoutLeaderTrainingLevels =>
        Set<ScoutLeaderTrainingLevel>();

    public DbSet<AttendanceList> AttendanceLists => Set<AttendanceList>();
    public DbSet<AttendanceListEntry> AttendanceListEntries => Set<AttendanceListEntry>();
    public DbSet<ModuleApproval> ModuleApprovals => Set<ModuleApproval>();
    public DbSet<AttendanceCorrection> AttendanceCorrections => Set<AttendanceCorrection>();

    // Módulos aprobados antes del sistema (#227)
    public DbSet<PriorModuleRecord> PriorModuleRecords => Set<PriorModuleRecord>();

    public DbSet<Notification> Notifications => Set<Notification>();

    // Práctica supervisada: cuadernillos y vínculos de asesoría (#250, #258)
    public DbSet<Booklet> Booklets => Set<Booklet>();
    public DbSet<Advisory> Advisories => Set<Advisory>();
    public DbSet<AdvisoryChange> AdvisoryChanges => Set<AdvisoryChange>();

    // Envíos del cuadernillo (#263)
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<SubmissionFile> SubmissionFiles => Set<SubmissionFile>();

    // Cotejo del tercer envío y uso de voluntarios (#300, #301)
    public DbSet<SubmissionModuleCheck> SubmissionModuleChecks => Set<SubmissionModuleCheck>();
    public DbSet<PresentedModule> PresentedModules => Set<PresentedModule>();
    public DbSet<VoluntaryModuleUse> VoluntaryModuleUses => Set<VoluntaryModuleUse>();

    // Revisión de envíos (#290)
    public DbSet<SubmissionReview> SubmissionReviews => Set<SubmissionReview>();
    public DbSet<FileObservation> FileObservations => Set<FileObservation>();

    // Comisión Revisora (#261)
    public DbSet<ReviewCommissionMembership> ReviewCommissionMemberships =>
        Set<ReviewCommissionMembership>();

    // Asignación de revisores (#265)
    public DbSet<ReviewAssignment> ReviewAssignments => Set<ReviewAssignment>();

    // Legacy Support (si existen consultas previas)
    public DbSet<ModuleAttendance> ModuleAttendances => Set<ModuleAttendance>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        configurationBuilder.Properties<TrainingLineId>().HaveConversion<TrainingLineIdConverter>();

        configurationBuilder
            .Properties<TrainingLevelId>()
            .HaveConversion<TrainingLevelIdConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Declara el ENUM nativo de Postgres en el modelo de EF (además del
        // registro a nivel de conexión en NpgsqlDataSourceBuilder.MapEnum);
        // ambos son necesarios para que EF genere el tipo de columna correcto.
        modelBuilder.HasPostgresEnum<GenderType>("gender_type");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ScoutDbContext).Assembly);
    }
}
