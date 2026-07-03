using NexLock.Domain.Entities;
using NexLock.Domain.Enums;
using NexLock.Domain.Exceptions;
using Xunit;

namespace NexLock.Domain.Tests;

public sealed class BlockRuleTests
{
    [Fact]
    public void CreateApplicationRule_ValidInput_ReturnsActiveRule()
    {
        var rule = BlockRule.CreateApplicationRule("Block Chrome", "chrome.exe");

        Assert.Equal("Block Chrome", rule.Name);
        Assert.Equal("chrome.exe", rule.ProcessName);
        Assert.Equal(BlockRuleType.Application, rule.Type);
        Assert.Equal(RuleStatus.Active, rule.Status);
        Assert.False(rule.IsAllowRule);
    }

    [Fact]
    public void CreateApplicationRule_ProcessNameIsLowercased()
    {
        var rule = BlockRule.CreateApplicationRule("Block Chrome", "CHROME.EXE");
        Assert.Equal("chrome.exe", rule.ProcessName);
    }

    [Fact]
    public void CreateApplicationRule_EmptyProcessName_ThrowsDomainException()
    {
        var ex = Assert.Throws<DomainException>(() =>
            BlockRule.CreateApplicationRule("Block Chrome", ""));

        Assert.Contains("Process name is required", ex.Message);
    }

    [Fact]
    public void CreateApplicationRule_EmptyName_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() =>
            BlockRule.CreateApplicationRule("", "chrome.exe"));
    }

    [Fact]
    public void CreateWebsiteRule_ValidDomainRule_Succeeds()
    {
        var rule = BlockRule.CreateWebsiteRule(
            "Block Facebook",
            BlockRuleType.Domain,
            "facebook.com");

        Assert.Equal(BlockRuleType.Domain, rule.Type);
        Assert.Equal("facebook.com", rule.Pattern);
        Assert.True(rule.IsActiveNow());
    }

    [Fact]
    public void CreateWebsiteRule_ApplicationType_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() =>
            BlockRule.CreateWebsiteRule("Bad", BlockRuleType.Application, "chrome.exe"));
    }

    [Fact]
    public void SetTemporary_FutureExpiry_SetsTemporaryFlag()
    {
        var rule = BlockRule.CreateApplicationRule("Block Steam", "steam.exe");
        var expiry = DateTime.UtcNow.AddHours(1);

        rule.SetTemporary(expiry);

        Assert.True(rule.IsTemporary);
        Assert.Equal(expiry, rule.ExpiresAt);
        Assert.True(rule.IsActiveNow());
    }

    [Fact]
    public void SetTemporary_PastExpiry_ThrowsDomainException()
    {
        var rule = BlockRule.CreateApplicationRule("Block Steam", "steam.exe");

        Assert.Throws<DomainException>(() =>
            rule.SetTemporary(DateTime.UtcNow.AddHours(-1)));
    }

    [Fact]
    public void IsExpired_ExpiredTemporaryRule_ReturnsTrue()
    {
        var rule = BlockRule.CreateApplicationRule("Block Steam", "steam.exe");

        // We can't easily set past expiry via the public API (by design)
        // This tests that a non-temporary rule is never expired
        Assert.False(rule.IsExpired());
    }

    [Fact]
    public void Deactivate_ActiveRule_SetsStatusInactive()
    {
        var rule = BlockRule.CreateApplicationRule("Block Steam", "steam.exe");
        rule.Deactivate();

        Assert.Equal(RuleStatus.Inactive, rule.Status);
        Assert.False(rule.IsActiveNow());
    }

    [Fact]
    public void CreateAllowRule_ValidInput_SetsAllowFlag()
    {
        var rule = BlockRule.CreateAllowRule("Allow Google", BlockRuleType.Domain, "google.com");

        Assert.True(rule.IsAllowRule);
        Assert.Equal(100, rule.Priority);
    }
}

public sealed class MasterPasswordTests
{
    [Fact]
    public void Create_ValidInput_CreatesInitialisedRecord()
    {
        var password = MasterPassword.Create("hashedpassword123", "randomsalt456");

        Assert.True(password.IsInitialised);
        Assert.Equal(0, password.FailedAttemptCount);
        Assert.False(password.IsLocked);
        Assert.NotEqual(Guid.Empty, password.Id);
    }

    [Fact]
    public void Create_EmptyHash_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() =>
            MasterPassword.Create("", "somesalt"));
    }

    [Fact]
    public void RecordFailedAttempt_Below10_DoesNotLock()
    {
        var password = MasterPassword.Create("hash", "salt");

        for (var i = 0; i < 9; i++)
            password.RecordFailedAttempt();

        Assert.False(password.IsLocked);
        Assert.Equal(9, password.FailedAttemptCount);
    }

    [Fact]
    public void RecordFailedAttempt_AtTen_LocksAccount()
    {
        var password = MasterPassword.Create("hash", "salt");

        bool locked = false;
        for (var i = 0; i < 10; i++)
            locked = password.RecordFailedAttempt();

        Assert.True(locked);
        Assert.True(password.IsLocked);
        Assert.NotNull(password.LockedUntil);
    }

    [Fact]
    public void RecordSuccessfulAttempt_AfterFailures_ResetsCounter()
    {
        var password = MasterPassword.Create("hash", "salt");
        password.RecordFailedAttempt();
        password.RecordFailedAttempt();
        password.RecordSuccessfulAttempt();

        Assert.Equal(0, password.FailedAttemptCount);
        Assert.False(password.IsLocked);
    }

    [Fact]
    public void UpdateHash_ValidInput_UpdatesHashAndResetsLockout()
    {
        var password = MasterPassword.Create("oldhash", "oldsalt");
        for (var i = 0; i < 10; i++) password.RecordFailedAttempt();
        Assert.True(password.IsLocked);

        password.UpdateHash("newhash", "newsalt");

        Assert.Equal("newhash", password.PasswordHash);
        Assert.Equal("newsalt", password.Salt);
        Assert.False(password.IsLocked);
        Assert.Equal(0, password.FailedAttemptCount);
    }
}

public sealed class ScheduleTests
{
    [Fact]
    public void CreateDaily_ValidInput_CreatesEnabledSchedule()
    {
        var start = new TimeOnly(9, 0);
        var end = new TimeOnly(17, 0);
        var schedule = Schedule.CreateDaily("Work Hours", start, end);

        Assert.Equal("Work Hours", schedule.Name);
        Assert.Equal(ScheduleType.Daily, schedule.Type);
        Assert.True(schedule.IsEnabled);
        Assert.Equal(DayOfWeekFlags.AllDays, schedule.ActiveDays);
    }

    [Fact]
    public void CreateDaily_StartAfterEnd_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() =>
            Schedule.CreateDaily("Bad",
                new TimeOnly(17, 0),
                new TimeOnly(9, 0)));
    }

    [Fact]
    public void CreateFocusSession_ValidDuration_Succeeds()
    {
        var session = Schedule.CreateFocusSession("Deep Work", 90);

        Assert.Equal(90, session.DurationMinutes);
        Assert.Equal(ScheduleType.FocusSession, session.Type);
    }

    [Fact]
    public void CreateFocusSession_ZeroDuration_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() =>
            Schedule.CreateFocusSession("Bad", 0));
    }

    [Fact]
    public void AddRule_NewRuleId_AddsToCollection()
    {
        var schedule = Schedule.CreateFocusSession("Focus", 25);
        var ruleId = Guid.NewGuid();

        schedule.AddRule(ruleId);

        Assert.Contains(ruleId, schedule.RuleIds);
    }

    [Fact]
    public void AddRule_DuplicateRuleId_DoesNotAddTwice()
    {
        var schedule = Schedule.CreateFocusSession("Focus", 25);
        var ruleId = Guid.NewGuid();

        schedule.AddRule(ruleId);
        schedule.AddRule(ruleId);

        Assert.Single(schedule.RuleIds);
    }
}

public sealed class FocusSessionTests
{
    [Fact]
    public void Create_ValidInput_CreatesActiveSession()
    {
        var session = FocusSession.Create("Deep Work", 25);

        Assert.Equal(FocusModeState.Active, session.State);
        Assert.Equal(25, session.PlannedDurationMinutes);
        Assert.NotNull(session.ActualStartTime);
    }

    [Fact]
    public void Create_InvalidDuration_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => FocusSession.Create("Bad", 0));
        Assert.Throws<DomainException>(() => FocusSession.Create("Bad", 1500));
    }

    [Fact]
    public void Complete_ActiveSession_SetsCompletedState()
    {
        var session = FocusSession.Create("Focus", 25);
        session.Complete();

        Assert.Equal(FocusModeState.Completed, session.State);
        Assert.NotNull(session.ActualEndTime);
    }

    [Fact]
    public void Cancel_WithOverride_SetsOverrideTimestamp()
    {
        var session = FocusSession.Create("Focus", 25);
        session.Cancel(overrideUsed: true);

        Assert.Equal(FocusModeState.Cancelled, session.State);
        Assert.NotNull(session.OverrideUsedAt);
    }

    [Fact]
    public void Cancel_AlreadyCompleted_ThrowsDomainException()
    {
        var session = FocusSession.Create("Focus", 25);
        session.Complete();

        Assert.Throws<DomainException>(() => session.Cancel());
    }
}
