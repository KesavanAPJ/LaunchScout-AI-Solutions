using Microsoft.EntityFrameworkCore;

namespace LaunchScout.Web.Data;

public class LaunchScoutDbContext(DbContextOptions<LaunchScoutDbContext> options) : DbContext(options)
{
    public DbSet<ResearchRequest> ResearchRequests => Set<ResearchRequest>();
    public DbSet<AgentStep> AgentSteps => Set<AgentStep>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<Competitor> Competitors => Set<Competitor>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ResearchRequest>(e =>
        {
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(r => r.Status);
            e.HasIndex(r => r.CreatedAt);
            e.HasMany(r => r.AgentSteps).WithOne().HasForeignKey(s => s.ResearchRequestId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(r => r.Competitors).WithOne().HasForeignKey(c => c.ResearchRequestId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.Report).WithOne().HasForeignKey<Report>(p => p.ResearchRequestId).OnDelete(DeleteBehavior.Cascade);
        });

        // A step is stored once per run, even if the same status is fetched twice.
        modelBuilder.Entity<AgentStep>().HasIndex(s => new { s.ResearchRequestId, s.Sequence }).IsUnique();
    }
}
