using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NexLock.Application.Auth;
using NexLock.Application.Blocking;
using NexLock.Application.Common.Interfaces;
using NexLock.Application.Dashboard;
using NexLock.Application.Scheduling;
using NexLock.Application.Website;
using NexLock.Domain.Interfaces;
using NexLock.Infrastructure.Notifications;  // NullNotificationService
using NexLock.Infrastructure.Persistence;
using NexLock.Infrastructure.Security;
using NexLock.Infrastructure.Website;
using NexLock.Infrastructure.Windows;

namespace NexLock.Infrastructure.Extensions;

/// <summary>
/// DI registration extension for all Infrastructure services.
/// Called from both the Windows Service and the UI host.
/// </summary>
public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string databasePath)
    {
        // --- Persistence ---
        services.AddDbContext<NexLockDbContext>(options =>
        {
            options.UseSqlite($"Data Source={databasePath}");

            // Enable sensitive data logging only in debug builds
#if DEBUG
            options.EnableSensitiveDataLogging();
            options.EnableDetailedErrors();
#endif
        });

        // --- Repositories ---
        services.AddScoped<IBlockRuleRepository, BlockRuleRepository>();
        services.AddScoped<IMasterPasswordRepository, MasterPasswordRepository>();
        services.AddScoped<IBlockEventRepository, BlockEventRepository>();
        services.AddScoped<IScheduleRepository, ScheduleRepository>();
        services.AddScoped<IFocusSessionRepository, FocusSessionRepository>();
        services.AddScoped<IRuleCategoryRepository, RuleCategoryRepository>();

        // --- Security services ---
        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
        services.AddSingleton<IKeyDerivationService, HkdfKeyDerivationService>();
        services.AddSingleton<IEncryptionService, AesGcmEncryptionService>();
        services.AddSingleton<ISecretProtector, DpapiSecretProtector>();

        // --- Application services ---
        services.AddScoped<AuthService>();
        services.AddScoped<BlockingService>();

        // --- Block rule cache (singleton — shared hot path) ---
        services.AddSingleton<IBlockRuleCache, BlockRuleCache>();

        // --- Windows enforcement services (singleton — own the monitors' lifetime) ---
        services.AddSingleton<ProcessTerminationService>();
        services.AddSingleton<EtwProcessMonitor>();
        services.AddSingleton<PollingProcessMonitor>();

        // --- Block event writer ---
        services.AddSingleton<IBlockEventWriter, BlockEventWriter>();

        // --- Website blocking services ---
        services.AddScoped<WebsiteBlockingService>();
        services.AddSingleton<IWebsiteRuleEngine, WebsiteRuleEngine>();
        services.AddSingleton<IHostsFileManager, HostsFileManager>();
        services.AddSingleton<IDnsSinkhole, DnsSinkhole>();
        services.AddSingleton<IWfpEngine, WfpEngine>();

        // --- Scheduling + Focus Mode services ---
        services.AddScoped<ScheduleService>();
        services.AddScoped<FocusSessionService>();

        // --- Dashboard + Event Log services ---
        services.AddScoped<DashboardService>();
        services.AddScoped<EventLogService>();

        // --- Notifications (NullObject default — Service overrides with real toast) ---
        services.AddSingleton<INotificationService, NullNotificationService>();

        return services;
    }

    /// <summary>
    /// Applies pending EF Core migrations and seeds system data.
    /// Call on application startup.
    /// </summary>
    public static async Task InitialiseDatabaseAsync(
        this IServiceProvider services,
        CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<NexLockDbContext>();

        // Apply migrations (creates DB if it doesn't exist)
        await context.Database.MigrateAsync(ct);

        // Configure SQLite pragmas for security and performance
        await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
        await context.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=ON;", ct);
        await context.Database.ExecuteSqlRawAsync("PRAGMA synchronous=NORMAL;", ct);

        // Seed system categories if not already seeded
        await SeedSystemCategoriesAsync(context, ct);
    }

    private static async Task SeedSystemCategoriesAsync(
        NexLockDbContext context,
        CancellationToken ct)
    {
        if (await context.RuleCategories.AnyAsync(c => c.IsSystem, ct))
            return;

        var systemCategories = new[]
        {
            ("Social Media",   "Facebook, Instagram, Twitter/X, TikTok, Snapchat, LinkedIn", "social",       "#1877F2"),
            ("Streaming",      "Netflix, YouTube, Twitch, Disney+, Spotify",                 "streaming",    "#E50914"),
            ("Gaming",         "Steam, Epic Games, gaming websites and platforms",            "gaming",       "#1B2838"),
            ("Shopping",       "Amazon, eBay, online retail stores",                          "shopping",     "#FF9900"),
            ("Adult",          "Pornographic websites, adult content, cam sites",             "adult",        "#FF4444"),
            ("Gambling",       "Online casinos, sports betting, poker sites",                 "gambling",     "#FFD700"),
            ("News",           "News websites, media outlets",                                "news",         "#007AFF"),
            ("Forums",         "Reddit, discussion boards, community forums",                 "forums",       "#FF6314"),
            ("AI",             "ChatGPT, Claude, AI tools and assistants",                    "ai",           "#7C3AED"),
            ("Productivity",   "Project management, note-taking, office tools",               "productivity", "#34D399"),
            ("Entertainment",  "General entertainment, humour, viral content",                "entertainment","#F59E0B"),
        };

        foreach (var (name, desc, icon, color) in systemCategories)
        {
            var category = Domain.Entities.RuleCategory.Create(name, desc, icon, color, isSystem: true);
            await context.RuleCategories.AddAsync(category, ct);
        }

        await context.SaveChangesAsync(ct);
    }
}
