using DSC.Domain.Entities;
using DSC.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class SubmissionConfiguration : IEntityTypeConfiguration<Submission>
{
    public const string SequenceIndex = "ux_submission_booklet_number_version";
    public const string UnderReviewIndex = "ux_submission_booklet_under_review";

    public void Configure(EntityTypeBuilder<Submission> builder)
    {
        builder.ToTable(
            "submission",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_submission_status",
                    $"status IN ('{SubmissionStatusCodes.UnderReview}','{SubmissionStatusCodes.Observed}','{SubmissionStatusCodes.Approved}')"
                );
                table.HasCheckConstraint(
                    "ck_submission_sequence",
                    "number BETWEEN 1 AND 3 AND version >= 1 AND (number > 1 OR version = 1)"
                );
                table.HasCheckConstraint(
                    "ck_submission_first_not_approved",
                    $"number <> 1 OR status <> '{SubmissionStatusCodes.Approved}'"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.BookletId).HasColumnName("booklet_id").IsRequired();
        builder.Property(x => x.Number).HasColumnName("number").IsRequired();
        builder.Property(x => x.Version).HasColumnName("version").IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion(
                value => value.ToCode(),
                value => SubmissionStatusCodes.ToSubmissionStatus(value)
            )
            .HasMaxLength(30)
            .IsRequired();
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at").IsRequired();
        builder
            .Property(x => x.SubmittedByPersonId)
            .HasColumnName("submitted_by_person_id")
            .IsRequired();
        builder.Ignore(x => x.SubmittedOn);

        builder
            .HasIndex(x => new
            {
                x.BookletId,
                x.Number,
                x.Version,
            })
            .IsUnique()
            .HasDatabaseName(SequenceIndex);
        builder
            .HasIndex(x => x.BookletId)
            .IsUnique()
            .HasFilter($"status = '{SubmissionStatusCodes.UnderReview}'")
            .HasDatabaseName(UnderReviewIndex);

        // Destino de la clave compuesta de la confirmación de nivel.
        builder.HasAlternateKey(x => new { x.Id, x.BookletId });

        builder
            .HasOne(x => x.Booklet)
            .WithMany(b => b.Submissions)
            .HasForeignKey(x => x.BookletId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.SubmittedBy)
            .WithMany()
            .HasForeignKey(x => x.SubmittedByPersonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class SubmissionFileConfiguration : IEntityTypeConfiguration<SubmissionFile>
{
    public void Configure(EntityTypeBuilder<SubmissionFile> builder)
    {
        builder.ToTable(
            "submission_file",
            table =>
                table.HasCheckConstraint(
                    "ck_submission_file_kind",
                    $"kind IN ('{SubmissionFileKindCodes.Booklet}','{SubmissionFileKindCodes.ProgramCycle}','{SubmissionFileKindCodes.Attachment}')"
                )
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.SubmissionId).HasColumnName("submission_id").IsRequired();
        builder.Property(x => x.FileId).HasColumnName("file_id").IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasConversion(
                value => value.ToCode(),
                value => SubmissionFileKindCodes.ToSubmissionFileKind(value)
            )
            .HasMaxLength(30)
            .IsRequired();

        builder.HasIndex(x => x.FileId).IsUnique();

        // Destino de la clave compuesta de la observación.
        builder.HasAlternateKey(x => new { x.Id, x.SubmissionId });

        builder
            .HasOne(x => x.Submission)
            .WithMany(s => s.Files)
            .HasForeignKey(x => x.SubmissionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.File)
            .WithOne()
            .HasForeignKey<SubmissionFile>(x => x.FileId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
