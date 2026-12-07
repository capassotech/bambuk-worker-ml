using BambukWorkerML.Persistence.Configurations;
using BambukWorkerML.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace BambukWorkerML.Persistence;

public class WorkerDbContext(DbContextOptions<WorkerDbContext> options) : DbContext(options)
{
    public DbSet<Job> Jobs => Set<Job>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new JobConfiguration());
    }
}
