using System.Runtime.InteropServices;

namespace NexLock.Infrastructure.Windows;

/// <summary>
/// P/Invoke declarations for process management Windows APIs.
///
/// Security considerations:
/// - TerminateProcess requires PROCESS_TERMINATE access right.
/// - OpenProcess with PROCESS_TERMINATE | PROCESS_QUERY_LIMITED_INFORMATION
///   is sufficient — we do NOT request PROCESS_ALL_ACCESS.
/// - All handles are closed via SafeHandle wrappers (no manual CloseHandle needed).
/// </summary>
internal static class NativeMethods
{
    // ── Process access rights ────────────────────────────────────────────────
    internal const uint PROCESS_TERMINATE = 0x0001;
    internal const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    internal const uint PROCESS_QUERY_INFORMATION = 0x0400;
    internal const uint SYNCHRONIZE = 0x00100000;

    // ── OpenProcess / TerminateProcess ───────────────────────────────────────
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern SafeProcessHandle OpenProcess(
        uint dwDesiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle,
        uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool TerminateProcess(SafeProcessHandle hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsProcessCritical(SafeProcessHandle hProcess, out bool critical);

    // ── QueryFullProcessImageName ────────────────────────────────────────────
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool QueryFullProcessImageName(
        SafeProcessHandle hProcess,
        uint dwFlags,
        System.Text.StringBuilder lpExeName,
        ref uint lpdwSize);
}

/// <summary>
/// A SafeHandle wrapper for process handles obtained via OpenProcess.
/// Ensures CloseHandle is always called even if an exception is thrown.
/// </summary>
internal sealed class SafeProcessHandle : SafeHandle
{
    public SafeProcessHandle() : base(IntPtr.Zero, ownsHandle: true) { }

    public override bool IsInvalid => handle == IntPtr.Zero || handle == new IntPtr(-1);

    protected override bool ReleaseHandle()
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr hObject);
        return CloseHandle(handle);
    }
}
