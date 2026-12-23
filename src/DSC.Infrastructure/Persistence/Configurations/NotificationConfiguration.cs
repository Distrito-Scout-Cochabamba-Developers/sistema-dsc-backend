using DSC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notification");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.RecipientPersonId).HasColumnName("recipient_person_id");
        builder
            .Property(x => x.Type)
            .HasColumnName("type")
            .HasMaxLength(Notification.TypeMaxLength)
            .IsRequired();
        builder
            .Property(x => x.Text)
            .HasColumnName("text")
            .HasMaxLength(Notification.TextMaxLength)
            .IsRequired();
        builder
            .Property(x => x.Link)
            .HasColumnName("link")
            .HasMaxLength(Notification.LinkMaxLength)
            .IsRequired();
        builder
            .Property(x => x.EventKey)
            .HasColumnName("event_key")
            .HasMaxLength(Notification.EventKeyMaxLength)
            .IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.ReadAt).HasColumnName("read_at");
        builder.Ignore(x => x.IsRead);

        builder
            .HasIndex(x => new { x.RecipientPersonId, x.EventKey })
            .IsUnique()
            .HasDatabaseName("ux_notification_recipient_event_key");
        builder
            .HasIndex(x => new { x.RecipientPersonId, x.CreatedAt })
            .HasDatabaseName("ix_notification_recipient_created_at");

        builder
            .HasOne(x => x.Recipient)
            .WithMany()
            .HasForeignKey(x => x.RecipientPersonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
