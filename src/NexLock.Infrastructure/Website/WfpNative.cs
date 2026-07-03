using System.Net;
using System.Runtime.InteropServices;

namespace NexLock.Infrastructure.Website;

/// <summary>
/// P/Invoke declarations for the Windows Filtering Platform (WFP) user-mode API.
///
/// All functions are in fwpuclnt.dll (Windows Filtering Platform User-Mode Client Library).
/// No driver signing is required for user-mode callers.
///
/// Key concepts:
/// - Session: a handle to the WFP filter engine (open once per service lifetime)
/// - Sublayer: groups our filters so we can remove them all at once
/// - Filter: an individual rule (block TCP to IP X, redirect DNS port, etc.)
/// - Condition: a filter's match criterion (remote address == X, port == 53, etc.)
///
/// References:
/// - https://docs.microsoft.com/en-us/windows/win32/fwp/windows-filtering-platform-start-page
/// - https://docs.microsoft.com/en-us/windows/win32/api/fwpmtypes/
/// </summary>
internal static class WfpNative
{
    private const string DllName = "fwpuclnt.dll";

    // ── Engine lifecycle ─────────────────────────────────────────────────────

    [DllImport(DllName, SetLastError = false, CharSet = CharSet.Unicode)]
    internal static extern uint FwpmEngineOpen0(
        [MarshalAs(UnmanagedType.LPWStr)] string? serverName,
        uint authnService,
        IntPtr authIdentity,
        ref FWPM_SESSION0 session,
        out IntPtr engineHandle);

    [DllImport(DllName, SetLastError = false)]
    internal static extern uint FwpmEngineClose0(IntPtr engineHandle);

    // ── Sublayer management ───────────────────────────────────────────────────

    [DllImport(DllName, SetLastError = false, CharSet = CharSet.Unicode)]
    internal static extern uint FwpmSubLayerAdd0(
        IntPtr engineHandle,
        ref FWPM_SUBLAYER0 subLayer,
        IntPtr sd);

    [DllImport(DllName, SetLastError = false)]
    internal static extern uint FwpmSubLayerDeleteByKey0(
        IntPtr engineHandle,
        ref Guid key);

    // ── Filter management ─────────────────────────────────────────────────────

    [DllImport(DllName, SetLastError = false, CharSet = CharSet.Unicode)]
    internal static extern uint FwpmFilterAdd0(
        IntPtr engineHandle,
        ref FWPM_FILTER0 filter,
        IntPtr sd,
        out ulong filterId);

    [DllImport(DllName, SetLastError = false)]
    internal static extern uint FwpmFilterDeleteById0(
        IntPtr engineHandle,
        ulong filterId);

    // ── Transaction management ────────────────────────────────────────────────

    [DllImport(DllName, SetLastError = false)]
    internal static extern uint FwpmTransactionBegin0(
        IntPtr engineHandle,
        uint flags);

    [DllImport(DllName, SetLastError = false)]
    internal static extern uint FwpmTransactionCommit0(IntPtr engineHandle);

    [DllImport(DllName, SetLastError = false)]
    internal static extern uint FwpmTransactionAbort0(IntPtr engineHandle);

    // ── Constants ─────────────────────────────────────────────────────────────

    internal const uint RPC_C_AUTHN_WINNT = 10;
    internal const uint FWP_ACTION_BLOCK  = 0x00001001;
    internal const uint FWP_ACTION_PERMIT = 0x00001002;

    // Layer GUIDs (well-known WFP layer identifiers)
    internal static readonly Guid FWPM_LAYER_ALE_AUTH_CONNECT_V4 =
        new("c86fd1bf-21cd-497e-a0bb-17425c885c58");
    internal static readonly Guid FWPM_LAYER_ALE_AUTH_CONNECT_V6 =
        new("4a72393b-319f-44bc-84c3-ba54dcb3b6b4");

    // Condition field GUIDs
    internal static readonly Guid FWPM_CONDITION_IP_REMOTE_ADDRESS =
        new("b235ae9a-1d64-49b8-a44c-5ff3d9095045");
    internal static readonly Guid FWPM_CONDITION_IP_REMOTE_PORT =
        new("c35a604d-d22b-4e1a-91a4-2bf31fb9d7fd");

    // ── Structs ───────────────────────────────────────────────────────────────

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct FWPM_SESSION0
    {
        public Guid  sessionKey;
        public FWPM_DISPLAY_DATA0 displayData;
        public uint  flags;
        public uint  txnWaitTimeoutInMSec;
        public uint  processId;
        public IntPtr sid;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? username;
        [MarshalAs(UnmanagedType.Bool)]
        public bool kernelMode;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct FWPM_DISPLAY_DATA0
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? name;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? description;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct FWPM_SUBLAYER0
    {
        public Guid subLayerKey;
        public FWPM_DISPLAY_DATA0 displayData;
        public uint flags;
        public IntPtr providerKey;
        public FWP_BYTE_BLOB providerData;
        public ushort weight;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWP_BYTE_BLOB
    {
        public uint  size;
        public IntPtr data;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct FWPM_FILTER0
    {
        public Guid filterKey;
        public FWPM_DISPLAY_DATA0 displayData;
        public uint flags;
        public IntPtr providerKey;
        public FWP_BYTE_BLOB providerData;
        public Guid layerKey;
        public Guid subLayerKey;
        public FWP_VALUE0 weight;
        public uint numFilterConditions;
        public IntPtr filterCondition;
        public FWPM_ACTION0 action;
        public ulong rawContext;
        public Guid reserved;
        public ulong filterId;
        public FWP_VALUE0 effectiveWeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWPM_ACTION0
    {
        public uint type;
        public Guid filterType;  // unused for BLOCK/PERMIT
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWP_VALUE0
    {
        public uint  type;
        public ulong value;  // interpreted based on type
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWPM_FILTER_CONDITION0
    {
        public Guid fieldKey;
        public uint matchType;
        public FWP_CONDITION_VALUE0 conditionValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWP_CONDITION_VALUE0
    {
        public uint  type;      // FWP_DATA_TYPE
        public uint  uint32Val; // used for IP address (IPv4) and port
    }

    // FWP_DATA_TYPE values we use
    internal const uint FWP_UINT8  = 0;
    internal const uint FWP_UINT16 = 1;
    internal const uint FWP_UINT32 = 2;
    internal const uint FWP_UINT64 = 3;
    internal const uint FWP_V4_ADDR_MASK = 13;  // for FWPM_CONDITION_IP_REMOTE_ADDRESS

    // FWP_MATCH_TYPE values
    internal const uint FWP_MATCH_EQUAL = 0;

    // Return code
    internal const uint ERROR_SUCCESS = 0;
}
