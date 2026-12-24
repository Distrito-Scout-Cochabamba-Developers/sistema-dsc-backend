using DSC.Domain.Entities;
using DSC.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class BookletConfiguration : IEntityTypeConfiguration<Booklet>
{
    public const string ActiveLeaderLevelIndex = "ux_booklet_leader_level_active";

    public void Configure(EntityTypeBuilder<Booklet> builder)
    {
        builder.ToTable(
            "booklet",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_booklet_status",
                    $"status IN ('{BookletStatusCodes.AwaitingAdvisor}','{BookletStatusCodes.InProgress}','{BookletStatusCodes.ThirdSubmissionApproved}','{BookletStatusCodes.LevelConfirmed}','{BookletStatusCodes.NotApproved}')"
                );
                table.HasCheckConstraint(
                    "ck_booklet_rejected_branch",
                    "(rejected_branch_id IS NULL AND branch_rejected_at IS NULL) OR (rejected_branch_id IS NOT NULL AND branch_rejected_at IS NOT NULL)"
                );
                table.HasCheckConstraint(
                    "ck_booklet_first_submission",
                    "num_nulls(branch_id, practice_start_date, cycle_end_date, second_submission_due_date, third_submission_due_date) IN (0, 5)"
                );
                table.HasCheckConstraint(
                    "ck_booklet_closure",
                    $"CASE status WHEN '{BookletStatusCodes.LevelConfirmed}' THEN num_nulls(closed_at, closed_by_person_id) = 0 WHEN '{BookletStatusCodes.NotApproved}' THEN num_nulls(closed_at, closed_by_person_id) = 0 AND btrim(coalesce(closure_reason, '')) <> '' ELSE num_nonnulls(closed_at, closed_by_person_id, closure_reason) = 0 END"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.LeaderPersonId).HasColumnName("leader_person_id").IsRequired();
        builder.Property(x => x.TrainingLevelId).HasColumnName("training_level_id").IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion(
                value => value.ToCode(),
                value => BookletStatusCodes.ToBookletStatus(value)
            )
            .HasMaxLength(30)
            .IsRequired();
        builder.Property(x => x.StartedAt).HasColumnName("started_at").IsRequired();
        builder.Property(x => x.ClosedAt).HasColumnName("closed_at");
        builder.Property(x => x.ClosureReason).HasColumnName("closure_reason").HasMaxLength(500);
        builder.Property(x => x.ClosedByPersonId).HasColumnName("closed_by_person_id");
        builder
            .HasOne(x => x.ClosedBy)
            .WithMany()
            .HasForeignKey(x => x.ClosedByPersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(x => x.ClosureAdvisorPersonId);
        builder.Property(x => x.RejectedBranchId).HasColumnName("rejected_branch_id");
        builder.Property(x => x.BranchRejectedAt).HasColumnName("branch_rejected_at");

        builder.Property(x => x.BranchId).HasColumnName("branch_id");
        builder.Property(x => x.PracticeStartDate).HasColumnName("practice_start_date");
        builder.Property(x => x.CycleEndDate).HasColumnName("cycle_end_date");
        builder
            .Property(x => x.SecondSubmissionDueDate)
            .HasColumnName("second_submission_due_date");
        builder.Property(x => x.ThirdSubmissionDueDate).HasColumnName("third_submission_due_date");

        builder.Ignore(x => x.KeyDates);
        builder.Ignore(x => x.NextSubmission);
        builder.Ignore(x => x.IsActive);
        builder.Ignore(x => x.IsClosed);
        builder.Ignore(x => x.HasOpenAdvisory);
        builder.Ignore(x => x.SubmissionUnderReview);
        builder.Ignore(x => x.AcceptedAdvisorPersonId);
        builder.Ignore(x => x.CurrentReviewAssignment);
        builder.Ignore(x => x.RejectedByPersonIds);

        builder
            .HasIndex(x => new { x.LeaderPersonId, x.TrainingLevelId })
            .HasDatabaseName(ActiveLeaderLevelIndex)
            .IsUnique()
            .HasFilter(
                $"status NOT IN ('{BookletStatusCodes.LevelConfirmed}','{BookletStatusCodes.NotApproved}')"
            );
        builder.HasIndex(x => x.LeaderPersonId);

        // Destino de la clave compuesta de la confirmación de nivel.
        builder.HasAlternateKey(x => new
        {
            x.Id,
            x.LeaderPersonId,
            x.TrainingLevelId,
        });

        builder
            .HasOne(x => x.Leader)
            .WithMany()
            .HasForeignKey(x => x.LeaderPersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.TrainingLevel)
            .WithMany()
            .HasForeignKey(x => x.TrainingLevelId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.RejectedBranch)
            .WithMany()
            .HasForeignKey(x => x.RejectedBranchId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.Branch)
            .WithMany()
            .HasForeignKey(x => x.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class AdvisoryConfiguration : IEntityTypeConfiguration<Advisory>
{
    public const string OpenBookletAdvisoryIndex = "ux_advisory_booklet_open";

    public void Configure(EntityTypeBuilder<Advisory> builder)
    {
        builder.ToTable(
            "advisory",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_advisory_status",
                    $"status IN ('{AdvisoryStatusCodes.Requested}','{AdvisoryStatusCodes.Accepted}','{AdvisoryStatusCodes.Rejected}','{AdvisoryStatusCodes.Terminated}','{AdvisoryStatusCodes.Cancelled}')"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.BookletId).HasColumnName("booklet_id").IsRequired();
        builder.Property(x => x.AdvisorPersonId).HasColumnName("advisor_person_id").IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion(
                value => value.ToCode(),
                value => AdvisoryStatusCodes.ToAdvisoryStatus(value)
            )
            .HasMaxLength(30)
            .IsRequired();
        builder.Property(x => x.RequestedAt).HasColumnName("requested_at").IsRequired();

        builder
            .HasIndex(x => x.BookletId, OpenBookletAdvisoryIndex)
            .IsUnique()
            .HasFilter(
                $"status IN ('{AdvisoryStatusCodes.Requested}','{AdvisoryStatusCodes.Accepted}')"
            );
        builder.HasIndex(x => x.BookletId, "IX_advisory_booklet_id");
        builder.HasIndex(x => x.AdvisorPersonId);

        builder
            .HasOne(x => x.Booklet)
            .WithMany(b => b.Advisories)
            .HasForeignKey(x => x.BookletId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.Advisor)
            .WithMany()
            .HasForeignKey(x => x.AdvisorPersonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class AdvisoryChangeConfiguration : IEntityTypeConfiguration<AdvisoryChange>
{
    public void Configure(EntityTypeBuilder<AdvisoryChange> builder)
    {
        builder.ToTable(
            "advisory_change",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_advisory_change_status",
                    $"status IN ('{AdvisoryStatusCodes.Requested}','{AdvisoryStatusCodes.Accepted}','{AdvisoryStatusCodes.Rejected}','{AdvisoryStatusCodes.Terminated}','{AdvisoryStatusCodes.Cancelled}')"
                );
                table.HasCheckConstraint(
                    "ck_advisory_change_reason",
                    "reason IS NULL OR length(btrim(reason)) > 0"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.AdvisoryId).HasColumnName("advisory_id").IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion(
                value => value.ToCode(),
                value => AdvisoryStatusCodes.ToAdvisoryStatus(value)
            )
            .HasMaxLength(30)
            .IsRequired();
        builder
            .Property(x => x.ChangedByPersonId)
            .HasColumnName("changed_by_person_id")
            .IsRequired();
        builder.Property(x => x.ChangedAt).HasColumnName("changed_at").IsRequired();
        builder
            .Property(x => x.Reason)
            .HasColumnName("reason")
            .HasMaxLength(AdvisoryChange.ReasonMaxLength);

        builder.HasIndex(x => new
        {
            x.AdvisoryId,
            x.ChangedAt,
            x.Id,
        });

        builder
            .HasOne(x => x.Advisory)
            .WithMany(a => a.Changes)
            .HasForeignKey(x => x.AdvisoryId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne(x => x.ChangedBy)
            .WithMany()
            .HasForeignKey(x => x.ChangedByPersonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
