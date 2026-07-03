using Microsoft.EntityFrameworkCore;
using NexLock.Domain.Entities;

namespace NexLock.Infrastructure.Persistence;

/// <summary>
/// The application's EF Core DbContext.
///
/// Design decisions:
/// - The database file lives in %AppData%\NexLock\nexlock.db
/// - WAL journal mode is enabled for better concurrent read performance
/// - Foreign keys are enforced at the SQLite level
/// - We do NOT enable lazy loading — all related data is loaded explicitly
///   to avoid N+1 queries and accidental data exposure
/// </summary>
public sealed class NexLockDbContext : DbContext
{
    public DbSet<MasterPassword> MasterPasswords { get; set; } = null!;
    public DbSet<BlockRule> BlockRules { get; set; } = null!;
    public DbSet<RuleCategory> RuleCategories { get; set; } = null!;
    public DbSet<Schedule> Schedules { get; set; } = null!;
    public DbSet<FocusSession> FocusSessions { get; set; } = null!;
    public DbSet<BlockEvent> BlockEvents { get; set; } = null!;

    public NexLockDbContext(DbContextOptions<NexLockDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Apply all configurations from this assembly
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NexLockDbContext).Assembly);
    }
}
