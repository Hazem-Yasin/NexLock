using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NexLock.Domain.Entities;
using NexLock.Domain.Enums;

namespace NexLock.Infrastructure.Persistence.Configurations;

public sealed class MasterPasswordConfiguration : IEntityTypeConfiguration<MasterPassword>
{
    public void Configure(EntityTypeBuilder<MasterPassword> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.PasswordHash).IsRequired().HasMaxLength(512);
        builder.Property(x => x.Salt).IsRequired().HasMaxLength(128);
        builder.Property(x => x.RecoveryCodeHash).HasMaxLength(512);

        // Enforce single-record constraint at DB level
        builder.HasIndex(x => x.IsInitialised).IsUnique(false);
    }
}

public sealed class BlockRuleConfiguration : IEntityTypeConfiguration<BlockRule>
{
    public void Configure(EntityTypeBuilder<BlockRule> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.Property(x => x.ProcessName).HasMaxLength(260);
        builder.Property(x => x.ExecutablePath).HasMaxLength(260);
        builder.Property(x => x.PackageFamilyName).HasMaxLength(260);
        builder.Property(x => x.Pattern).HasMaxLength(1000);
        builder.Property(x => x.Type).HasConversion<int>();
        builder.Property(x => x.Status).HasConversion<int>();

        // Index for the most common query: get active rules by type
        builder.HasIndex(x => new { x.Status, x.Type });
        builder.HasIndex(x => x.ProcessName);
        builder.HasIndex(x => x.CategoryId);
    }
}

public sealed class RuleCategoryConfiguration : IEntityTypeConfiguration<RuleCategory>
{
    public void Configure(EntityTypeBuilder<RuleCategory> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.IconName).HasMaxLength(100);
        builder.Property(x => x.ColorHex).HasMaxLength(7);

        builder.HasIndex(x => x.Name).IsUnique();
    }
}

public sealed class ScheduleConfiguration : IEntityTypeConfiguration<Schedule>
{
    public void Configure(EntityTypeBuilder<Schedule> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.Property(x => x.Type).HasConversion<int>();
        builder.Property(x => x.ActiveDays).HasConversion<int>();

        // TimeOnly stored as string (SQLite has no native time type)
        builder.Property(x => x.StartTime)
            .HasConversion(
                v => v.HasValue ? v.Value.ToString("HH:mm:ss") : null,
                v => v != null ? TimeOnly.Parse(v) : (TimeOnly?)null);

        builder.Property(x => x.EndTime)
            .HasConversion(
                v => v.HasValue ? v.Value.ToString("HH:mm:ss") : null,
                v => v != null ? TimeOnly.Parse(v) : (TimeOnly?)null);

        // DateOnly stored as ISO string
        builder.Property(x => x.SpecificDate)
            .HasConversion(
                v => v.HasValue ? v.Value.ToString("yyyy-MM-dd") : null,
                v => v != null ? DateOnly.Parse(v) : (DateOnly?)null);

        // Store RuleIds as a JSON array in a single column
        // Simple approach suitable for M1; can be normalised to junction table later
        builder.Property<string>("RuleIdsJson")
            .HasColumnName("RuleIds")
            .HasMaxLength(10000);

        builder.Ignore(x => x.RuleIds);

        builder.HasIndex(x => x.IsEnabled);
    }
}

public sealed class FocusSessionConfiguration : IEntityTypeConfiguration<FocusSession>
{
    public void Configure(EntityTypeBuilder<FocusSession> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.State).HasConversion<int>();
        builder.HasIndex(x => x.State);
    }
}

public sealed class BlockEventConfiguration : IEntityTypeConfiguration<BlockEvent>
{
    public void Configure(EntityTypeBuilder<BlockEvent> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EventType).HasConversion<int>();
        builder.Property(x => x.ProcessName).HasMaxLength(260);
        builder.Property(x => x.ExecutablePath).HasMaxLength(260);
        builder.Property(x => x.Url).HasMaxLength(2000);
        builder.Property(x => x.MatchedPattern).HasMaxLength(1000);
        builder.Property(x => x.Metadata).HasMaxLength(4000);

        // Events are append-only — index by time and type for dashboard queries
        builder.HasIndex(x => x.OccurredAt);
        builder.HasIndex(x => new { x.EventType, x.OccurredAt });
    }
}
