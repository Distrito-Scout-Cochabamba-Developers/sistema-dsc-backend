using DSC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class AttendanceListConfiguration : IEntityTypeConfiguration<AttendanceList>
{
    public const string ScheduleIndex = "ux_attendance_list_schedule";

    public void Configure(EntityTypeBuilder<AttendanceList> builder)
    {
        builder.ToTable("attendance_list");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder
            .Property(x => x.TrainingModuleScheduleId)
            .HasColumnName("training_module_schedule_id")
            .IsRequired();

        builder
            .Property(x => x.TrainingModuleSessionId)
            .HasColumnName("training_module_session_id")
            .IsRequired();

        builder.Property(x => x.RecordedByUserId).HasColumnName("recorded_by_user_id").IsRequired();

        builder.Property(x => x.RecordedAt).HasColumnName("recorded_at").IsRequired();

        builder.HasIndex(x => x.TrainingModuleScheduleId).IsUnique().HasDatabaseName(ScheduleIndex);

        // Destino de la clave compuesta de sus entradas.
        builder.HasAlternateKey(x => new { x.Id, x.TrainingModuleSessionId });

        builder.HasIndex(x => x.RecordedByUserId);

        builder
            .HasOne(x => x.Schedule)
            .WithOne(x => x.AttendanceList)
            .HasForeignKey<AttendanceList>(x => new
            {
                x.TrainingModuleScheduleId,
                x.TrainingModuleSessionId,
            })
            .HasPrincipalKey<TrainingModuleSchedule>(x => new { x.Id, x.TrainingModuleSessionId })
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(x => x.RecordedByUser)
            .WithMany()
            .HasForeignKey(x => x.RecordedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class AttendanceListEntryConfiguration : IEntityTypeConfiguration<AttendanceListEntry>
{
    public void Configure(EntityTypeBuilder<AttendanceListEntry> builder)
    {
        builder.ToTable("attendance_list_entry");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.AttendanceListId).HasColumnName("attendance_list_id").IsRequired();

        builder
            .Property(x => x.TrainingModuleEnrollmentId)
            .HasColumnName("training_module_enrollment_id")
            .IsRequired();

        builder
            .Property(x => x.TrainingModuleSessionId)
            .HasColumnName("training_module_session_id")
            .IsRequired();

        builder.Property(x => x.Present).HasColumnName("present").IsRequired();

        builder.HasIndex(x => new { x.AttendanceListId, x.TrainingModuleEnrollmentId }).IsUnique();

        builder.HasIndex(x => x.TrainingModuleEnrollmentId);

        builder
            .HasOne(x => x.AttendanceList)
            .WithMany(x => x.Entries)
            .HasForeignKey(x => new { x.AttendanceListId, x.TrainingModuleSessionId })
            .HasPrincipalKey(x => new { x.Id, x.TrainingModuleSessionId })
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasOne(x => x.Enrollment)
            .WithMany()
            .HasForeignKey(x => new { x.TrainingModuleEnrollmentId, x.TrainingModuleSessionId })
            .HasPrincipalKey(x => new { x.Id, x.TrainingModuleSessionId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class AttendanceCorrectionConfiguration : IEntityTypeConfiguration<AttendanceCorrection>
{
    public void Configure(EntityTypeBuilder<AttendanceCorrection> builder)
    {
        builder.ToTable("attendance_correction");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder
            .Property(x => x.AttendanceListEntryId)
            .HasColumnName("attendance_list_entry_id")
            .IsRequired();
        builder.Property(x => x.PreviousPresent).HasColumnName("previous_present").IsRequired();
        builder.Property(x => x.NewPresent).HasColumnName("new_present").IsRequired();
        builder
            .Property(x => x.CorrectedByUserId)
            .HasColumnName("corrected_by_user_id")
            .IsRequired();
        builder.Property(x => x.CorrectedAt).HasColumnName("corrected_at").IsRequired();
        builder
            .Property(x => x.Reason)
            .HasColumnName("reason")
            .HasMaxLength(AttendanceCorrection.ReasonMaxLength);
        builder.HasIndex(x => new { x.AttendanceListEntryId, x.CorrectedAt });
        builder
            .HasOne(x => x.AttendanceListEntry)
            .WithMany()
            .HasForeignKey(x => x.AttendanceListEntryId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.CorrectedByUser)
            .WithMany()
            .HasForeignKey(x => x.CorrectedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
