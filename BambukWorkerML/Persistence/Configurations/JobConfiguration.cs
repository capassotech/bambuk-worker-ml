using BambukWorkerML.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BambukWorkerML.Persistence.Configurations;

public class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public void Configure(EntityTypeBuilder<Job> builder)
    {
        builder.ToTable("Jobs");
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Tipo).HasMaxLength(100).IsRequired();
        builder.Property(j => j.Estado).HasMaxLength(50).IsRequired();
        builder.Property(j => j.WorkerId).HasMaxLength(200);
        builder.Property(j => j.VentaMeliId).HasMaxLength(100);
        builder.HasIndex(j => new { j.Estado, j.Tipo });
        builder.HasIndex(j => j.VentaMeliId);
    }
}
