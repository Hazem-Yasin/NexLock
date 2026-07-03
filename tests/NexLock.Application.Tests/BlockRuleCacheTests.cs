using NexLock.Application.Common.Interfaces;
using NexLock.Infrastructure.Windows;
using Xunit;

namespace NexLock.Application.Tests;

public sealed class BlockRuleCacheTests
{
    private static BlockRuleCache CreateCache(IReadOnlyList<CachedBlockRule> rules)
    {
        var cache = new BlockRuleCache();
        cache.Refresh(rules);
        return cache;
    }

    [Fact]
    public void Evaluate_ExactProcessNameMatch_ShouldBlock()
    {
        var cache = CreateCache([
            new CachedBlockRule(Guid.NewGuid(), "Block Steam",
                ProcessName: "steam.exe",
                ExecutablePath: null, PackageFamilyName: null,
                IsAllow: false, Priority: 0)
        ]);

        var result = cache.Evaluate("steam.exe", null);

        Assert.True(result.ShouldBlock);
        Assert.Equal("Block Steam", result.MatchedRuleName);
    }

    [Fact]
    public void Evaluate_ProcessNameCaseInsensitive_ShouldBlock()
    {
        var cache = CreateCache([
            new CachedBlockRule(Guid.NewGuid(), "Block Chrome",
                "chrome.exe", null, null, false, 0)
        ]);

        // System delivers "Chrome.exe" — must still match
        var result = cache.Evaluate("Chrome.exe", null);
        Assert.True(result.ShouldBlock);
    }

    [Fact]
    public void Evaluate_NoMatchingRule_ShouldNotBlock()
    {
        var cache = CreateCache([
            new CachedBlockRule(Guid.NewGuid(), "Block Steam",
                "steam.exe", null, null, false, 0)
        ]);

        var result = cache.Evaluate("discord.exe", null);
        Assert.False(result.ShouldBlock);
    }

    [Fact]
    public void Evaluate_AllowRuleWinsOverBlockRule_ShouldNotBlock()
    {
        // Block all, but allow a specific path
        var cache = CreateCache([
            new CachedBlockRule(Guid.NewGuid(), "Block Chrome", "chrome.exe",
                null, null, IsAllow: false, Priority: 0),
            new CachedBlockRule(Guid.NewGuid(), "Allow Work Chrome", "chrome.exe",
                @"c:\program files\google\chrome\application\chrome.exe",
                null, IsAllow: true, Priority: 100)
        ]);

        // Path-specific allow rule should win
        var result = cache.Evaluate(
            "chrome.exe",
            @"C:\Program Files\Google\Chrome\Application\chrome.exe");

        Assert.False(result.ShouldBlock);
    }

    [Fact]
    public void Evaluate_BlockByFullPath_ShouldBlock()
    {
        var path = @"C:\Games\steam.exe";
        var cache = CreateCache([
            new CachedBlockRule(Guid.NewGuid(), "Block Steam Path",
                ProcessName: null,
                ExecutablePath: path,
                null, false, 0)
        ]);

        var result = cache.Evaluate("steam.exe", path);
        Assert.True(result.ShouldBlock);
    }

    [Fact]
    public void Evaluate_BlockByFullPath_WrongPath_ShouldNotBlock()
    {
        var cache = CreateCache([
            new CachedBlockRule(Guid.NewGuid(), "Block Steam Path",
                null, @"C:\Games\steam.exe", null, false, 0)
        ]);

        // Same exe name but different path — should NOT match path rule
        var result = cache.Evaluate("steam.exe", @"C:\OtherFolder\steam.exe");
        Assert.False(result.ShouldBlock);
    }

    [Fact]
    public void Evaluate_EmptyCache_ShouldNotBlock()
    {
        var cache = CreateCache([]);
        var result = cache.Evaluate("chrome.exe", null);
        Assert.False(result.ShouldBlock);
    }

    [Fact]
    public void Refresh_NewRuleSet_ImmediatelyEffective()
    {
        var cache = new BlockRuleCache();

        // Empty — should not block
        Assert.False(cache.Evaluate("steam.exe", null).ShouldBlock);

        // Add a rule
        cache.Refresh([
            new CachedBlockRule(Guid.NewGuid(), "Block Steam",
                "steam.exe", null, null, false, 0)
        ]);

        // Should now block
        Assert.True(cache.Evaluate("steam.exe", null).ShouldBlock);
    }

    [Fact]
    public void Refresh_ClearedRuleSet_StopsBlocking()
    {
        var cache = CreateCache([
            new CachedBlockRule(Guid.NewGuid(), "Block Steam",
                "steam.exe", null, null, false, 0)
        ]);

        Assert.True(cache.Evaluate("steam.exe", null).ShouldBlock);

        // Clear the cache
        cache.Refresh([]);

        Assert.False(cache.Evaluate("steam.exe", null).ShouldBlock);
    }

    [Fact]
    public void Evaluate_HighPriorityRuleMatchedFirst_ReturnsCorrectRule()
    {
        var lowId = Guid.NewGuid();
        var highId = Guid.NewGuid();

        var cache = CreateCache([
            new CachedBlockRule(lowId, "Low Priority Rule",
                "chrome.exe", null, null, false, Priority: 0),
            new CachedBlockRule(highId, "High Priority Rule",
                "chrome.exe", null, null, false, Priority: 100)
        ]);

        var result = cache.Evaluate("chrome.exe", null);
        Assert.True(result.ShouldBlock);
        // High priority should be matched
        Assert.Equal(highId, result.MatchedRuleId);
    }

    [Fact]
    public void Count_ReflectsLoadedRules()
    {
        var cache = new BlockRuleCache();
        Assert.Equal(0, cache.Count);

        cache.Refresh([
            new CachedBlockRule(Guid.NewGuid(), "R1", "a.exe", null, null, false, 0),
            new CachedBlockRule(Guid.NewGuid(), "R2", "b.exe", null, null, false, 0),
        ]);
        Assert.Equal(2, cache.Count);
    }
}
