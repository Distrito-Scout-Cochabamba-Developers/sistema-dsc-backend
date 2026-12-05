using DSC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class PriorModuleRecordConfiguration : IEntityTypeConfiguration<PriorModuleRecord>
{
    public const string CertificateIndex = "ux_prior_module_record_certificate";
    public const string ModuleDateIndex = "ux_prior_module_record_person_module_date";

    public void Configure(EntityTypeBuilder<PriorModuleRecord> builder)
    {
        builder.ToTable("prior_module_record");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.PersonId).HasColumnName("person_id").IsRequired();
        builder.Property(x => x.TrainingModuleId).HasColumnName("training_module_id").IsRequired();
        builder.Property(x => x.ApprovalDate).HasColumnName("approval_date").IsRequired();
        builder
            .Property(x => x.CertificateFileId)
            .HasColumnName("certificate_file_id")
            .IsRequired();
        builder
            .Property(x => x.Notes)
            .HasColumnName("notes")
            .HasMaxLength(PriorModuleRecord.NotesMaxLength);
        builder
            .Property(x => x.RegisteredByUserId)
            .HasColumnName("registered_by_user_id")
            .IsRequired();
        builder.Property(x => x.RegisteredAt).HasColumnName("registered_at").IsRequired();

        builder.HasIndex(x => x.CertificateFileId).IsUnique().HasDatabaseName(CertificateIndex);
        builder
            .HasIndex(x => new
            {
                x.PersonId,
                x.TrainingModuleId,
                x.ApprovalDate,
            })
            .IsUnique()
            .HasDatabaseName(ModuleDateIndex);

        builder
            .HasOne(x => x.ScoutLeader)
            .WithMany()
            .HasForeignKey(x => x.PersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.TrainingModule)
            .WithMany()
            .HasForeignKey(x => x.TrainingModuleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.CertificateFile)
            .WithMany()
            .HasForeignKey(x => x.CertificateFileId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.RegisteredByUser)
            .WithMany()
            .HasForeignKey(x => x.RegisteredByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
