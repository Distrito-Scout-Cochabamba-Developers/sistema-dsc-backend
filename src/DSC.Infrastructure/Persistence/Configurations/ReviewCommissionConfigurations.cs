using DSC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class ReviewCommissionMembershipConfiguration
    : IEntityTypeConfiguration<ReviewCommissionMembership>
{
    public const string OpenIndex = "ux_review_commission_membership_open";

    internal const string KnownStatus =
        $"status IN ('{ReviewCommissionMembershipStatus.Pending}','{ReviewCommissionMembershipStatus.Accepted}','{ReviewCommissionMembershipStatus.Rejected}','{ReviewCommissionMembershipStatus.Expired}','{ReviewCommissionMembershipStatus.Cancelled}','{ReviewCommissionMembershipStatus.Removed}')";

    public void Configure(EntityTypeBuilder<ReviewCommissionMembership> builder)
    {
        builder.ToTable(
            "review_commission_membership",
            table =>
            {
                table.HasCheckConstraint("ck_review_commission_membership_status", KnownStatus);
                table.HasCheckConstraint(
                    "ck_review_commission_membership_expiry",
                    "expires_at > invited_at"
                );
            }
        );
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.PersonId).HasColumnName("person_id").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
        builder.Property(x => x.InvitedAt).HasColumnName("invited_at").IsRequired();
        builder.Property(x => x.ExpiresAt).HasColumnName("expires_at").IsRequired();

        builder
            .HasIndex(x => x.PersonId, OpenIndex)
            .IsUnique()
            .HasFilter(
                $"status IN ('{ReviewCommissionMembershipStatus.Pending}','{ReviewCommissionMembershipStatus.Accepted}')"
            );
        builder.HasIndex(x => x.PersonId);

        builder
            .HasOne(x => x.ScoutLeader)
            .WithMany()
            .HasForeignKey(x => x.PersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasMany(x => x.Changes)
            .WithOne()
            .HasForeignKey(x => x.MembershipId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ReviewCommissionMembershipChangeConfiguration
    : IEntityTypeConfiguration<ReviewCommissionMembershipChange>
{
    public void Configure(EntityTypeBuilder<ReviewCommissionMembershipChange> builder)
    {
        builder.ToTable(
            "review_commission_membership_change",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_review_commission_membership_change_status",
                    ReviewCommissionMembershipConfiguration.KnownStatus
                );
                table.HasCheckConstraint(
                    "ck_review_commission_membership_change_user",
                    $"(changed_by_user_id IS NULL) = (status = '{ReviewCommissionMembershipStatus.Expired}')"
                );
            }
        );
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.MembershipId).HasColumnName("membership_id").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
        builder.Property(x => x.ChangedByUserId).HasColumnName("changed_by_user_id");
        builder.Property(x => x.ChangedAt).HasColumnName("changed_at").IsRequired();
        builder
            .Property(x => x.Reason)
            .HasColumnName("reason")
            .HasMaxLength(ReviewCommissionMembership.ReasonMaxLength);

        builder
            .HasOne(x => x.ChangedByUser)
            .WithMany()
            .HasForeignKey(x => x.ChangedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
