using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecruitmentModule.Domain.Entity;

namespace RecruitmentModule.Domain.EntityTypeConfiguration;

/// <summary>
/// Maps <see cref="ApplicationEvaluation"/> onto <c>recruitment.application_evaluation</c>, which the DDL script owns
/// (ADR-D002).
/// </summary>
internal sealed class ApplicationEvaluationConfiguration : IEntityTypeConfiguration<ApplicationEvaluation>
{
    public void Configure(EntityTypeBuilder<ApplicationEvaluation> b)
    {
        b.ToTable("application_evaluation", t => t.ExcludeFromMigrations());
        b.HasKey(e => e.Id);

        b.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(e => e.ApplicationId).HasColumnName("application_id");
        b.Property(e => e.Rating).HasColumnName("rating");
        b.Property(e => e.Recommendation).HasColumnName("recommendation");
        b.Property(e => e.Comment).HasColumnName("comment");
        b.Property(e => e.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        b.Property(e => e.CreatedBy).HasColumnName("created_by");
        b.Property(e => e.CreatedByName).HasColumnName("created_by_name");
        b.Property(e => e.CreatedByRole).HasColumnName("created_by_role");
        b.Property(e => e.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnUpdate();
        b.Property(e => e.Version).HasColumnName("version").IsConcurrencyToken().ValueGeneratedOnAddOrUpdate();

        b.HasOne<Application>().WithMany().HasForeignKey(e => e.ApplicationId).OnDelete(DeleteBehavior.Cascade);
    }
}
