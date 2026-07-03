namespace NexLock.Domain.Enums;

public enum RuleStatus
{
    Active = 0,
    Inactive = 1,
    Paused = 2
}

public enum BlockRuleType
{
    Application = 0,
    ExecutablePath = 1,
    Website = 2,
    Domain = 3,
    Keyword = 4,
    Category = 5,
    Wildcard = 6,
    Regex = 7
}

public enum ScheduleType
{
    Daily = 0,
    Weekly = 1,
    SpecificDate = 2,
    FocusSession = 3,
    WorkMode = 4,
    StudyMode = 5,
    SleepMode = 6
}

public enum DayOfWeekFlags
{
    None = 0,
    Monday = 1,
    Tuesday = 2,
    Wednesday = 4,
    Thursday = 8,
    Friday = 16,
    Saturday = 32,
    Sunday = 64,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekend = Saturday | Sunday,
    AllDays = Weekdays | Weekend
}

public enum FocusModeState
{
    Idle = 0,
    Active = 1,
    Paused = 2,
    Completed = 3,
    Cancelled = 4
}

public enum BlockEventType
{
    ApplicationBlocked = 0,
    WebsiteBlocked = 1,
    FocusSessionStarted = 2,
    FocusSessionEnded = 3,
    ScheduleActivated = 4,
    ScheduleDeactivated = 5,
    PasswordChanged = 6,
    UnauthorizedAccess = 7
}
