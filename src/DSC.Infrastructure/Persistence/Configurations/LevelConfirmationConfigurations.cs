using DSC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DSC.Infrastructure.Persistence.Configurations;

/// <summary>Las claves compuestas garantizan que envío, cuadernillo y nivel otorgado son del mismo dirigente.</summary>
public class LevelConfirmationConfiguration : IEntityTypeConfiguration<LevelConfirmation>
{
    public void Configure(EntityTypeBuilder<LevelConfirmation> builder)
    {
        builder.ToTable("level_confirmation");

        builder.HasKey(x => x.SubmissionId);
        builder.Property(x => x.SubmissionId).HasColumnName("submission_id").ValueGeneratedNever();
        builder.Property(x => x.BookletId).HasColumnName("booklet_id").IsRequired();
        builder.Property(x => x.PersonId).HasColumnName("person_id").IsRequired();
        builder.Property(x => x.TrainingLevelId).HasColumnName("training_level_id").IsRequired();
        builder.Property(x => x.GrantedLevelId).HasColumnName("granted_level_id").IsRequired();

        builder.HasIndex(x => x.BookletId).IsUnique();
        builder.HasIndex(x => x.PersonId);

        builder
            .HasOne(x => x.Submission)
            .WithOne()
            .HasForeignKey<LevelConfirmation>(x => new { x.SubmissionId, x.BookletId })
            .HasPrincipalKey<Submission>(x => new { x.Id, x.BookletId })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.Booklet)
            .WithOne()
            .HasForeignKey<LevelConfirmation>(x => new
            {
                x.BookletId,
                x.PersonId,
                x.TrainingLevelId,
            })
            .HasPrincipalKey<Booklet>(x => new
            {
                x.Id,
                x.LeaderPersonId,
                x.TrainingLevelId,
            })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.GrantedLevel)
            .WithMany()
            .HasForeignKey(x => new
            {
                x.GrantedLevelId,
                x.PersonId,
                x.TrainingLevelId,
            })
            .HasPrincipalKey(x => new
            {
                x.Id,
                x.PersonId,
                x.TrainingLevelId,
            })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasMany(x => x.VoluntaryUses)
            .WithOne(x => x.Confirmation)
            .HasForeignKey(x => x.SubmissionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class VoluntaryModuleUseConfiguration : IEntityTypeConfiguration<VoluntaryModuleUse>
{
    public void Configure(EntityTypeBuilder<VoluntaryModuleUse> builder)
    {
        builder.ToTable("voluntary_module_use");

        builder.HasKey(x => new { x.SubmissionId, x.TrainingModuleId });
        builder.Property(x => x.SubmissionId).HasColumnName("submission_id");
        builder.Property(x => x.TrainingModuleId).HasColumnName("training_module_id");

        builder
            .HasOne<PresentedModule>()
            .WithOne()
            .HasForeignKey<VoluntaryModuleUse>(x => new { x.SubmissionId, x.TrainingModuleId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
