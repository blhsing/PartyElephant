using System.Runtime.InteropServices;
using System.Text;

namespace PartyElephant.Core.Broadcast;

/// <summary>Encrypts an API key for storage (plan 4.11: DPAPI for the current Windows user).</summary>
public interface IKeyProtector
{
    /// <summary>Base64 of the encrypted bytes.</summary>
    string Protect(string plain);
    /// <summary>The plain text, or null when the blob cannot be read (another user, another machine, damaged).</summary>
    string? Unprotect(string protectedBase64);
}

/// <summary>
/// Windows DPAPI (CryptProtectData, current-user scope) with an app-specific extra secret, so another program of the
/// same user cannot read the keys by accident. No package needed. Windows only.
/// </summary>
public sealed class DpapiKeyProtector : IKeyProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PartyElephant.endpoints.v1");
    private const int UiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptProtectData(ref Blob dataIn, IntPtr description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptProtectData(ref Blob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob dataIn, IntPtr description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);

    public string Protect(string plain) => Protect(plain, withEntropy: true);

    /// <summary><paramref name="withEntropy"/> false makes a blob like another program would (tests of the import).</summary>
    public string Protect(string plain, bool withEntropy) => Convert.ToBase64String(Run(Encoding.UTF8.GetBytes(plain), protect: true, withEntropy)
        ?? throw new InvalidOperationException("DPAPI could not encrypt the key"));

    public string? Unprotect(string protectedBase64) => Unprotect(protectedBase64, withEntropy: true);

    /// <summary>
    /// <paramref name="withEntropy"/> false reads a blob made without the extra secret (another program's, for the
    /// one-time import); the result is re-encrypted with our own secret by the caller.
    /// </summary>
    public string? Unprotect(string protectedBase64, bool withEntropy)
    {
        try
        {
            var bytes = Run(Convert.FromBase64String(protectedBase64), protect: false, withEntropy);
            return bytes is null ? null : Encoding.UTF8.GetString(bytes);
        }
        catch (FormatException) { return null; }
    }

    private static byte[]? Run(byte[] input, bool protect, bool withEntropy)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("DPAPI needs Windows");
        var inHandle = GCHandle.Alloc(input, GCHandleType.Pinned);
        var entHandle = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        try
        {
            var data = new Blob { Size = input.Length, Data = inHandle.AddrOfPinnedObject() };
            var ent = new Blob { Size = Entropy.Length, Data = entHandle.AddrOfPinnedObject() };
            Blob result;
            bool ok = protect
                ? (withEntropy ? CryptProtectData(ref data, IntPtr.Zero, ref ent, IntPtr.Zero, IntPtr.Zero, UiForbidden, out result)
                               : CryptProtectData(ref data, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out result))
                : (withEntropy ? CryptUnprotectData(ref data, IntPtr.Zero, ref ent, IntPtr.Zero, IntPtr.Zero, UiForbidden, out result)
                               : CryptUnprotectData(ref data, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out result));
            if (!ok) return null;
            try
            {
                var bytes = new byte[result.Size];
                Marshal.Copy(result.Data, bytes, 0, result.Size);
                return bytes;
            }
            finally { LocalFree(result.Data); }
        }
        finally { inHandle.Free(); entHandle.Free(); }
    }
}
