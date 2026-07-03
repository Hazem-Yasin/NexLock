using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;
using Microsoft.Extensions.Logging;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Windows;

/// <summary>
/// ETW-based real-time process creation monitor.
///
/// Architecture:
/// - Uses a kernel ETW session to subscribe to ProcessStart events.
/// - Runs on a dedicated background thread (ETW delivery is synchronous).
/// - The callback fires in O(microseconds) before the process is fully loaded —
///   giving us time to terminate it before the user sees it.
///
/// Elevation requirement:
/// - ETW kernel sessions require admin rights. The Windows Service runs as
///   LocalSystem, so this is always satisfied in the Service process.
/// - The UI process does NOT run this monitor.
///
/// Reliability:
/// - ETW sessions survive the monitoring thread crashing — the kernel buffers events.
/// - We dispose the session on shutdown (ETW sessions auto-cleaned if process dies).
///
/// Limitations:
/// - Protected Processes (PP/PPL) like antivirus cannot be terminated even with
///   PROCESS_TERMINATE. We log and move on — not a security gap for NexLock's scope.
/// </summary>
public sealed class EtwProcessMonitor : IDisposable
{
    private const string SessionName = "NexLock-ProcessMonitor";

    private TraceEventSession? _session;
    private Thread? _processingThread;
    private readonly IBlockRuleCache _cache;
    private readonly ProcessTerminationService _terminator;
    private readonly IBlockEventWriter _eventWriter;
    private readonly ILogger<EtwProcessMonitor> _logger;

    // Fires on the ETW delivery thread — UI layer subscribes for notifications
    public event Action<BlockedProcessEvent>? ProcessBlocked;

    public EtwProcessMonitor(
        IBlockRuleCache cache,
        ProcessTerminationService terminator,
        IBlockEventWriter eventWriter,
        ILogger<EtwProcessMonitor> logger)
    {
        _cache = cache;
        _terminator = terminator;
        _eventWriter = eventWriter;
        _logger = logger;
    }

    /// <summary>
    /// Starts the ETW session on a dedicated background thread.
    /// Returns immediately; monitoring runs asynchronously.
    /// </summary>
    public void Start(CancellationToken stoppingToken)
    {
        // ETW requires admin rights — fail fast with a clear message
        if (!TraceEventSession.IsElevated() ?? true)
        {
            throw new InvalidOperationException(
                "ETW process monitoring requires administrator privileges. " +
                "The NexLock Service must run as LocalSystem or Administrator.");
        }

        // Dispose any existing session with the same name (leftover from crash)
        TraceEventSession.GetActiveSession(SessionName)?.Dispose();

        _session = new TraceEventSession(SessionName)
        {
            StopOnDispose = true
        };

        _session.EnableKernelProvider(KernelTraceEventParser.Keywords.Process);

        _processingThread = new Thread(() => RunEventLoop(stoppingToken))
        {
            IsBackground = true,
            Name = "NexLock-ETW-Monitor",
            Priority = ThreadPriority.AboveNormal  // ensure we get events promptly
        };

        stoppingToken.Register(Stop);
        _processingThread.Start();

        _logger.LogInformation("ETW process monitor started (session: {Session})", SessionName);
    }

    private void RunEventLoop(CancellationToken stoppingToken)
    {
        if (_session == null) return;

        _session.Source.Kernel.ProcessStart += OnProcessStart;

        // This call blocks until the session is disposed
        _session.Source.Process();

        _logger.LogInformation("ETW event loop exited.");
    }

    private void OnProcessStart(Microsoft.Diagnostics.Tracing.Parsers.Kernel.ProcessTraceData data)
    {
        try
        {
            var processName = Path.GetFileName(data.ImageFileName).ToLowerInvariant();
            var exePath = data.ImageFileName;
            var pid = data.ProcessID;

            var decision = _cache.Evaluate(processName, exePath);
            if (!decision.ShouldBlock) return;

            _logger.LogInformation(
                "Blocking process: {Name} (PID {Pid}) — matched rule '{Rule}'",
                processName, pid, decision.MatchedRuleName);

            // Terminate immediately
            _terminator.Terminate(pid, processName);

            // Write audit log asynchronously (fire-and-forget — don't block ETW thread)
            _ = _eventWriter.WriteApplicationBlockedAsync(
                processName, exePath, decision.MatchedRuleId, pid);

            // Notify UI
            ProcessBlocked?.Invoke(new BlockedProcessEvent(
                processName, exePath, pid,
                decision.MatchedRuleName ?? "Unknown Rule",
                DateTime.UtcNow));
        }
        catch (Exception ex)
        {
            // Never throw from ETW callback — it will kill the session
            _logger.LogError(ex, "Error in ETW ProcessStart handler for PID {Pid}", data.ProcessID);
        }
    }

    private void Stop()
    {
        _session?.Dispose();
        _session = null;
    }

    public void Dispose() => Stop();
}

/// <summary>
/// Value object representing a blocked process event, passed to subscribers.
/// </summary>
public sealed record BlockedProcessEvent(
    string ProcessName,
    string ExecutablePath,
    int Pid,
    string MatchedRuleName,
    DateTime OccurredAt);
