namespace NexLock.Shared.Constants;

public static class AppConstants
{
    public const string ApplicationName = "NexLock";
    public const string ServiceName = "NexLockService";
    public const string ServiceDisplayName = "NexLock Protection Service";
    public const string ServiceDescription = "Enforces application and website blocking rules for NexLock.";

    public static string AppDataPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            ApplicationName);

    public static string DatabasePath =>
        Path.Combine(AppDataPath, "nexlock.db");

    public static string LogPath =>
        Path.Combine(AppDataPath, "logs");
}
