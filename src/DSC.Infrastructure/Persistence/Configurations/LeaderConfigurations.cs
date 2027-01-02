using DSC.Domain.Entities;
using DSC.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class ScoutLeaderConfiguration : IEntityTypeConfiguration<ScoutLeader>
{
    public void Configure(EntityTypeBuilder<ScoutLeader> builder)
    {
        builder.ToTable("scout_leader");

        builder.HasKey(x => x.PersonId);
        builder.Property(x => x.PersonId).HasColumnName("person_id");

        builder
            .Property(x => x.IsSpeakerEligible)
            .HasColumnName("is_speaker_eligible")
            .HasDefaultValue(false)
            .IsRequired();
    }
}

public class ScoutLeaderTrainingLevelConfiguration
    : IEntityTypeConfiguration<ScoutLeaderTrainingLevel>
{
    public const string CurrentLevelIndex = "ux_scout_leader_training_level_current";
    public const string CertificateIndex = "IX_scout_leader_training_level_certificate_file_id";

    public void Configure(EntityTypeBuilder<ScoutLeaderTrainingLevel> builder)
    {
        builder.ToTable(
            "scout_leader_training_level",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_scout_leader_training_level_origin",
                    $"origin IN ('{TrainingOriginCodes.ManualRegistration}','{TrainingOriginCodes.LevelConfirmation}')"
                );
                table.HasCheckConstraint(
                    "ck_scout_leader_training_level_withdrawal",
                    "(withdrawn_at IS NULL AND withdrawn_by_user_id IS NULL AND withdrawal_reason IS NULL) OR (withdrawn_at IS NOT NULL AND withdrawn_by_user_id IS NOT NULL AND withdrawal_reason IS NOT NULL AND length(btrim(withdrawal_reason)) > 0)"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.PersonId).HasColumnName("person_id").IsRequired();
        builder.Property(x => x.TrainingLevelId).HasColumnName("training_level_id").IsRequired();
        builder
            .Property(x => x.Origin)
            .HasColumnName("origin")
            .HasConversion(
                value => value.ToCode(),
                value => TrainingOriginCodes.ToTrainingLevelOrigin(value)
            )
            .HasMaxLength(30)
            .IsRequired();
        builder.Property(x => x.GrantedOn).HasColumnName("granted_on").IsRequired();
        builder.Property(x => x.GrantedByUserId).HasColumnName("granted_by_user_id").IsRequired();
        builder.Property(x => x.GrantedAt).HasColumnName("granted_at").IsRequired();
        builder.Property(x => x.CertificateFileId).HasColumnName("certificate_file_id");
        builder.Property(x => x.Notes).HasColumnName("notes");
        builder
            .Property(x => x.WithdrawalReason)
            .HasColumnName("withdrawal_reason")
            .HasMaxLength(ScoutLeaderTrainingLevel.WithdrawalReasonMaxLength);
        builder.Property(x => x.WithdrawnByUserId).HasColumnName("withdrawn_by_user_id");
        builder.Property(x => x.WithdrawnAt).HasColumnName("withdrawn_at");

        builder
            .HasIndex(x => new { x.PersonId, x.TrainingLevelId })
            .HasDatabaseName(CurrentLevelIndex)
            .IsUnique()
            .HasFilter("withdrawn_at IS NULL");
        builder.HasIndex(x => x.CertificateFileId).HasDatabaseName(CertificateIndex).IsUnique();

        // Destino de la clave compuesta de la confirmación de nivel.
        builder.HasAlternateKey(x => new
        {
            x.Id,
            x.PersonId,
            x.TrainingLevelId,
        });

        builder
            .HasOne(x => x.ScoutLeader)
            .WithMany(sl => sl.TrainingLevels)
            .HasForeignKey(x => x.PersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.TrainingLevel)
            .WithMany(tl => tl.LeaderLevels)
            .HasForeignKey(x => x.TrainingLevelId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.GrantedByUser)
            .WithMany()
            .HasForeignKey(x => x.GrantedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.CertificateFile)
            .WithMany()
            .HasForeignKey(x => x.CertificateFileId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.WithdrawnByUser)
            .WithMany()
            .HasForeignKey(x => x.WithdrawnByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
