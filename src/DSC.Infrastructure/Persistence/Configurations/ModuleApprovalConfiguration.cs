using DSC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class ModuleApprovalConfiguration : IEntityTypeConfiguration<ModuleApproval>
{
    public void Configure(EntityTypeBuilder<ModuleApproval> builder)
    {
        builder.ToTable(
            "module_approval",
            table =>
                table.HasCheckConstraint(
                    "ck_module_approval_date",
                    "(approved AND approval_date IS NOT NULL) OR (NOT approved AND approval_date IS NULL)"
                )
        );
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder
            .Property(x => x.TrainingModuleEnrollmentId)
            .HasColumnName("training_module_enrollment_id")
            .IsRequired();
        builder.Property(x => x.Approved).HasColumnName("approved").IsRequired();
        builder.Property(x => x.ApprovalDate).HasColumnName("approval_date");
        builder.Property(x => x.EvaluatedAt).HasColumnName("evaluated_at").IsRequired();
        builder.HasIndex(x => x.TrainingModuleEnrollmentId).IsUnique();
        builder
            .HasOne(x => x.Enrollment)
            .WithMany()
            .HasForeignKey(x => x.TrainingModuleEnrollmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
