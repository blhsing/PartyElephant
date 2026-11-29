using System.Net;
using System.Runtime.InteropServices;

namespace PartyElephant.Net.Upstream;

/// <summary>IPv4 neighbour (ARP) table via iphlpapi GetIpNetTable. No elevation needed.</summary>
public static class ArpTable
{
    [DllImport("iphlpapi.dll")]
    private static extern int GetIpNetTable(IntPtr pIpNetTable, ref int pdwSize, bool bOrder);

    private const int RowSize = 24; // MIB_IPNETROW: index, physLen, phys[8], addr, type

    /// <summary>MAC ("aa:bb:cc:dd:ee:ff") for an IPv4 address, or null.</summary>
    public static string? MacFor(string ip)
    {
        if (!IPAddress.TryParse(ip, out var addr) || addr.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return null;
        var target = BitConverter.ToUInt32(addr.GetAddressBytes(), 0);
        var size = 0;
        GetIpNetTable(IntPtr.Zero, ref size, false);
        if (size <= 0) return null;
        var buf = Marshal.AllocHGlobal(size);
        try
        {
            if (GetIpNetTable(buf, ref size, false) != 0) return null;
            var n = Marshal.ReadInt32(buf);
            for (var i = 0; i < n; i++)
            {
                var row = buf + 4 + i * RowSize;
                var physLen = Marshal.ReadInt32(row + 4);
                var a = (uint)Marshal.ReadInt32(row + 16);
                var type = Marshal.ReadInt32(row + 20);
                if (a != target || physLen != 6 || type == 2 /* invalid */) continue;
                var mac = new byte[6];
                Marshal.Copy(row + 8, mac, 0, 6);
                if (mac.All(b => b == 0) || mac.All(b => b == 0xFF)) continue;
                return string.Join(':', mac.Select(b => b.ToString("x2")));
            }
            return null;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }
}
