using System.Runtime.InteropServices;

namespace PartyElephant.Net.Upstream;

/// <summary>P/Invoke for the Native Wifi API (wlanapi.dll). Structures are read by offset.</summary>
internal static class WlanNative
{
    public const int WLAN_INTERFACE_INFO_SIZE = 16 + 512 + 4;
    public const int WLAN_PROFILE_INFO_SIZE = 512 + 4;
    public const int OpcodeCurrentConnection = 7;   // wlan_intf_opcode_current_connection
    public const int ConnectionModeProfile = 0;     // wlan_connection_mode_profile
    public const int BssTypeInfrastructure = 1;     // dot11_BSS_type_infrastructure
    public const int StateConnected = 1;            // wlan_interface_state_connected
    public const uint ErrorNotFound = 1168;

    [DllImport("wlanapi.dll")]
    public static extern uint WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);

    [DllImport("wlanapi.dll")]
    public static extern void WlanFreeMemory(IntPtr pMemory);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanGetProfileList(IntPtr hClientHandle, ref Guid pInterfaceGuid, IntPtr pReserved, out IntPtr ppProfileList);

    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
    public static extern uint WlanSetProfile(IntPtr hClientHandle, ref Guid pInterfaceGuid, uint dwFlags,
        string strProfileXml, string? strAllUserProfileSecurity, bool bOverwrite, IntPtr pReserved, out uint pdwReasonCode);

    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
    public static extern uint WlanDeleteProfile(IntPtr hClientHandle, ref Guid pInterfaceGuid, string strProfileName, IntPtr pReserved);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanConnect(IntPtr hClientHandle, ref Guid pInterfaceGuid, ref WLAN_CONNECTION_PARAMETERS pConnectionParameters, IntPtr pReserved);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanScan(IntPtr hClientHandle, ref Guid pInterfaceGuid, IntPtr pDot11Ssid, IntPtr pIeData, IntPtr pReserved);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanQueryInterface(IntPtr hClientHandle, ref Guid pInterfaceGuid, int opCode, IntPtr pReserved,
        out uint pdwDataSize, out IntPtr ppData, out int pWlanOpcodeValueType);

    public const int WLAN_AVAILABLE_NETWORK_SIZE = 628;
    public const int WLAN_BSS_ENTRY_SIZE = 360;
    public const uint AvailableNetworkConnected = 1;   // WLAN_AVAILABLE_NETWORK_CONNECTED
    public const uint AvailableNetworkHasProfile = 2;  // WLAN_AVAILABLE_NETWORK_HAS_PROFILE

    [DllImport("wlanapi.dll")]
    public static extern uint WlanGetAvailableNetworkList(IntPtr hClientHandle, ref Guid pInterfaceGuid, uint dwFlags,
        IntPtr pReserved, out IntPtr ppAvailableNetworkList);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanGetNetworkBssList(IntPtr hClientHandle, ref Guid pInterfaceGuid, IntPtr pDot11Ssid,
        int dot11BssType, bool bSecurityEnabled, IntPtr pReserved, out IntPtr ppWlanBssList);

    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
    public static extern uint WlanReasonCodeToString(uint dwReasonCode, int dwBufferSize, [Out] char[] pStringBuffer, IntPtr pReserved);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WLAN_CONNECTION_PARAMETERS
    {
        public int wlanConnectionMode;
        [MarshalAs(UnmanagedType.LPWStr)] public string strProfile;
        public IntPtr pDot11Ssid;
        public IntPtr pDesiredBssidList;
        public int dot11BssType;
        public uint dwFlags;
    }

    public static string ReasonToString(uint reason)
    {
        var buf = new char[512];
        return WlanReasonCodeToString(reason, buf.Length, buf, IntPtr.Zero) == 0
            ? new string(buf).TrimEnd('\0') : $"reason {reason}";
    }
}
