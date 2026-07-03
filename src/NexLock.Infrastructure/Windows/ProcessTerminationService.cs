using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;
using NexLock.Infrastructure.Windows;

namespace NexLock.Infrastructure.Windows;

/// <summary>
/// Wraps all process kill/query operations.
///
/// Design decisions:
/// - We NEVER kill a process marked as critical (system processes) — that would BSOD the machine.
/// - We check IsProcessCritical before every termination.
/// - All Win32 errors are logged and swallowed; callers check the bool return.
/// - The exit code we pass to TerminateProcess is 0xDEAD (arbitrary; used in logs to identify
///   NexLock-initiated terminations vs. natural exits).
/// </summary>
public sealed class ProcessTerminationService(ILogger<ProcessTerminationService> logger)
{
    private const uint NexLockExitCode = 0xDEAD;
    private const uint MaxPathLength = 1024;

    /// <summary>
    /// Terminates a process by PID.
    /// Returns true if terminated (or already gone), false on failure.
    /// </summary>
    public bool Terminate(int pid, string processName)
    {
        if (pid <= 4)
        {
            // PIDs 0 (Idle) and 4 (System) are kernel processes — never touch them
            logger.LogWarning("Refused to terminate kernel PID {Pid}", pid);
            return false;
        }

        using var handle = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_TERMINATE | NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,
            false,
            (uint)pid);

        if (handle.IsInvalid)
        {
            var err = Marshal.GetLastWin32Error();
            if (err == 5)  // ERROR_ACCESS_DENIED
            {
                logger.LogWarning("Access denied terminating PID {Pid} ({Name})", pid, processName);
            }
            else if (err == 87)  // ERROR_INVALID_PARAMETER — process already gone
            {
                logger.LogDebug("PID {Pid} already exited when we tried to terminate it", pid);
                return true;
            }
            return false;
        }

        // Safety check: never kill a critical (system) process
        if (NativeMethods.IsProcessCritical(handle, out var isCritical) && isCritical)
        {
            logger.LogError(
                "Refused to terminate critical system process PID {Pid} ({Name})", pid, processName);
            return false;
        }

        var result = NativeMethods.TerminateProcess(handle, NexLockExitCode);
        if (result)
        {
            logger.LogInformation(
                "Terminated blocked process: {Name} (PID {Pid})", processName, pid);
        }
        else
        {
            logger.LogWarning(
                "TerminateProcess failed for PID {Pid} ({Name}), Win32Error={Error}",
                pid, processName, Marshal.GetLastWin32Error());
        }

        return result;
    }

    /// <summary>
    /// Gets the full executable path of a running process.
    /// Returns null on access denied or if the process has already exited.
    /// </summary>
    public string? GetExecutablePath(int pid)
    {
        using var handle = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,
            false,
            (uint)pid);

        if (handle.IsInvalid)
            return null;

        var sb = new StringBuilder((int)MaxPathLength);
        var size = MaxPathLength;

        return NativeMethods.QueryFullProcessImageName(handle, 0, sb, ref size)
            ? sb.ToString()
            : null;
    }

    /// <summary>
    /// Attempts to terminate all running instances of a process by name.
    /// Returns count of processes terminated.
    /// </summary>
    public int TerminateAllByName(string processName)
    {
        var killed = 0;
        try
        {
            // Strip .exe suffix for Process.GetProcessesByName
            var name = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? processName[..^4]
                : processName;

            foreach (var proc in Process.GetProcessesByName(name))
            {
                using (proc)
                {
                    if (Terminate(proc.Id, processName))
                        killed++;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error enumerating processes by name: {Name}", processName);
        }

        return killed;
    }
}
