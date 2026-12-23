using DSC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class SubmissionModuleCheckConfiguration : IEntityTypeConfiguration<SubmissionModuleCheck>
{
    public void Configure(EntityTypeBuilder<SubmissionModuleCheck> builder)
    {
        builder.ToTable(
            "submission_module_check",
            table =>
                table.HasCheckConstraint(
                    "ck_submission_module_check_requirement",
                    "num_nulls(min_mandatory_modules_count, total_modules_count, meets_requirement) IN (0, 3)"
                )
        );

        builder.HasKey(x => x.SubmissionId);
        builder.Property(x => x.SubmissionId).HasColumnName("submission_id").ValueGeneratedNever();
        builder.Property(x => x.AsOf).HasColumnName("as_of").IsRequired();
        builder
            .Property(x => x.MinMandatoryModulesCount)
            .HasColumnName("min_mandatory_modules_count");
        builder.Property(x => x.TotalModulesCount).HasColumnName("total_modules_count");
        builder.Property(x => x.MeetsRequirement).HasColumnName("meets_requirement");

        builder
            .HasOne<Submission>()
            .WithOne(s => s.ModuleCheck)
            .HasForeignKey<SubmissionModuleCheck>(x => x.SubmissionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasMany(x => x.Modules)
            .WithOne()
            .HasForeignKey(x => x.SubmissionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PresentedModuleConfiguration : IEntityTypeConfiguration<PresentedModule>
{
    public void Configure(EntityTypeBuilder<PresentedModule> builder)
    {
        builder.ToTable("presented_module");

        builder.HasKey(x => new { x.SubmissionId, x.TrainingModuleId });
        builder.Property(x => x.SubmissionId).HasColumnName("submission_id");
        builder.Property(x => x.TrainingModuleId).HasColumnName("training_module_id");
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
        builder.Property(x => x.Mandatory).HasColumnName("is_mandatory").IsRequired();
        builder.Property(x => x.ApprovalDate).HasColumnName("approval_date").IsRequired();

        builder
            .HasOne<TrainingModule>()
            .WithMany()
            .HasForeignKey(x => x.TrainingModuleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class VoluntaryModuleUseConfiguration : IEntityTypeConfiguration<VoluntaryModuleUse>
{
    public void Configure(EntityTypeBuilder<VoluntaryModuleUse> builder)
    {
        builder.ToTable("voluntary_module_use");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.PersonId).HasColumnName("person_id").IsRequired();
        builder.Property(x => x.TrainingModuleId).HasColumnName("training_module_id").IsRequired();
        builder.Property(x => x.GrantedLevelId).HasColumnName("granted_level_id").IsRequired();

        builder.HasIndex(x => new { x.GrantedLevelId, x.TrainingModuleId }).IsUnique();
        builder.HasIndex(x => x.PersonId);

        builder
            .HasOne<ScoutLeader>()
            .WithMany()
            .HasForeignKey(x => x.PersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<TrainingModule>()
            .WithMany()
            .HasForeignKey(x => x.TrainingModuleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.GrantedLevel)
            .WithMany()
            .HasForeignKey(x => x.GrantedLevelId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
