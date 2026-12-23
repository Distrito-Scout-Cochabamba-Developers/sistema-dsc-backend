using DSC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class SubmissionReviewConfiguration : IEntityTypeConfiguration<SubmissionReview>
{
    public void Configure(EntityTypeBuilder<SubmissionReview> builder)
    {
        builder.ToTable("submission_review");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.SubmissionId).HasColumnName("submission_id").IsRequired();
        builder.Property(x => x.ReviewerPersonId).HasColumnName("reviewer_person_id").IsRequired();
        builder.Property(x => x.FinishedAt).HasColumnName("finished_at").IsRequired();

        // El índice único de la relación impide dos revisiones del mismo envío.
        builder
            .HasOne<Submission>()
            .WithOne(s => s.Review)
            .HasForeignKey<SubmissionReview>(x => x.SubmissionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.Reviewer)
            .WithMany()
            .HasForeignKey(x => x.ReviewerPersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasMany(x => x.Observations)
            .WithOne()
            .HasForeignKey(x => x.ReviewId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class FileObservationConfiguration : IEntityTypeConfiguration<FileObservation>
{
    public void Configure(EntityTypeBuilder<FileObservation> builder)
    {
        builder.ToTable(
            "file_observation",
            table => table.HasCheckConstraint("ck_file_observation_text", "btrim(text) <> ''")
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ReviewId).HasColumnName("review_id").IsRequired();
        builder.Property(x => x.SubmissionFileId).HasColumnName("submission_file_id").IsRequired();
        builder
            .Property(x => x.Text)
            .HasColumnName("text")
            .HasMaxLength(FileObservation.TextMaxLength)
            .IsRequired();

        builder
            .HasOne<SubmissionFile>()
            .WithOne(f => f.Observation)
            .HasForeignKey<FileObservation>(x => x.SubmissionFileId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
