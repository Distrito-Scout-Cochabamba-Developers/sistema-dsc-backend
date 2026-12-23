using DSC.Domain.Entities;
using DSC.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class ReviewAssignmentConfiguration : IEntityTypeConfiguration<ReviewAssignment>
{
    public const string OpenBookletAssignmentIndex = "ux_review_assignment_booklet_open";

    internal const string KnownStatus =
        $"status IN ('{ReviewAssignmentStatusCodes.Pending}','{ReviewAssignmentStatusCodes.Accepted}','{ReviewAssignmentStatusCodes.Rejected}','{ReviewAssignmentStatusCodes.Replaced}')";

    public void Configure(EntityTypeBuilder<ReviewAssignment> builder)
    {
        builder.ToTable(
            "review_assignment",
            table => table.HasCheckConstraint("ck_review_assignment_status", KnownStatus)
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.BookletId).HasColumnName("booklet_id").IsRequired();
        builder.Property(x => x.ReviewerPersonId).HasColumnName("reviewer_person_id").IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion(
                value => value.ToCode(),
                value => ReviewAssignmentStatusCodes.ToReviewAssignmentStatus(value)
            )
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(x => x.AssignedAt).HasColumnName("assigned_at").IsRequired();
        builder.Ignore(x => x.IsCurrent);

        builder
            .HasIndex(x => x.BookletId, OpenBookletAssignmentIndex)
            .IsUnique()
            .HasFilter(
                $"status IN ('{ReviewAssignmentStatusCodes.Pending}','{ReviewAssignmentStatusCodes.Accepted}')"
            );
        builder.HasIndex(x => x.BookletId, "IX_review_assignment_booklet_id");
        builder.HasIndex(x => x.ReviewerPersonId);

        builder
            .HasOne(x => x.Booklet)
            .WithMany(b => b.ReviewAssignments)
            .HasForeignKey(x => x.BookletId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.Reviewer)
            .WithMany()
            .HasForeignKey(x => x.ReviewerPersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasMany(x => x.Changes)
            .WithOne()
            .HasForeignKey(x => x.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ReviewAssignmentChangeConfiguration : IEntityTypeConfiguration<ReviewAssignmentChange>
{
    public void Configure(EntityTypeBuilder<ReviewAssignmentChange> builder)
    {
        builder.ToTable(
            "review_assignment_change",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_review_assignment_change_status",
                    ReviewAssignmentConfiguration.KnownStatus
                );
                table.HasCheckConstraint(
                    "ck_review_assignment_change_person",
                    $"changed_by_person_id IS NOT NULL OR status IN ('{ReviewAssignmentStatusCodes.Pending}','{ReviewAssignmentStatusCodes.Replaced}')"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.AssignmentId).HasColumnName("assignment_id").IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion(
                value => value.ToCode(),
                value => ReviewAssignmentStatusCodes.ToReviewAssignmentStatus(value)
            )
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(x => x.ChangedByPersonId).HasColumnName("changed_by_person_id");
        builder.Property(x => x.ChangedAt).HasColumnName("changed_at").IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(255);

        builder
            .HasOne<Person>()
            .WithMany()
            .HasForeignKey(x => x.ChangedByPersonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
