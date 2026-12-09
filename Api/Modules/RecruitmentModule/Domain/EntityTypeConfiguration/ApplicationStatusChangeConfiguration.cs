using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecruitmentModule.Domain.Entity;

namespace RecruitmentModule.Domain.EntityTypeConfiguration;

/// <summary>
/// Maps <see cref="ApplicationStatusChange"/> onto <c>recruitment.application_status_history</c>, which the DDL script
/// owns (ADR-D002).
/// </summary>
internal sealed class ApplicationStatusChangeConfiguration : IEntityTypeConfiguration<ApplicationStatusChange>
{
    public void Configure(EntityTypeBuilder<ApplicationStatusChange> b)
    {
        b.ToTable("application_status_history", t => t.ExcludeFromMigrations());
        b.HasKey(c => c.Id);

        b.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(c => c.ApplicationId).HasColumnName("application_id");
        b.Property(c => c.FromStatus).HasColumnName("from_status");
        b.Property(c => c.ToStatus).HasColumnName("to_status");
        b.Property(c => c.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        b.Property(c => c.CreatedBy).HasColumnName("created_by");
        b.Property(c => c.CreatedByName).HasColumnName("created_by_name");
        b.Property(c => c.CreatedByRole).HasColumnName("created_by_role");
        b.Property(c => c.IsCorrection).HasColumnName("is_correction");

        b.HasOne<Application>().WithMany().HasForeignKey(c => c.ApplicationId).OnDelete(DeleteBehavior.Cascade);
    }
}
