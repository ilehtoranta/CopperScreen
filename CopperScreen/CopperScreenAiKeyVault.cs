using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace CopperScreen;

// Optional persistence on Windows. Do not use a file fallback on other hosts.
internal sealed class CopperScreenAiKeyVault(string target)
{
    private const uint Generic = 1;
    private const uint LocalMachine = 2;
    private const int NotFound = 1168;

    internal static bool IsAvailable => OperatingSystem.IsWindows();

    internal bool HasKey => TryRead(includeKey: false, out _);

    internal string? Read() => TryRead(includeKey: true, out var key) ? key : null;

    private bool TryRead(bool includeKey, out string? key)
    {
        key = null;
        EnsureAvailable();
        if (!CredRead(target, Generic, 0, out var pointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == NotFound) return false;
            throw new Win32Exception(error);
        }

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            if (credential.BlobSize is 0 or > 512 || credential.Blob == IntPtr.Zero) return false;
            var bytes = new byte[credential.BlobSize];
            Span<char> chars = stackalloc char[bytes.Length];
            try
            {
                Marshal.Copy(credential.Blob, bytes, 0, bytes.Length);
                // Menu visibility checks should not leave a managed copy of the key.
                var value = chars[..Encoding.UTF8.GetChars(bytes, chars)];
                if (!CopperScreenAiStartup.IsValidKey(value)) return false;
                if (includeKey) key = new string(value);
                return true;
            }
            finally
            {
                chars.Clear();
                Array.Clear(bytes);
                Marshal.Copy(bytes, 0, credential.Blob, bytes.Length);
            }
        }
        finally { CredFree(pointer); }
    }

    internal void Save(string key)
    {
        EnsureAvailable();
        if (!CopperScreenAiStartup.IsValidKey(key)) throw new ArgumentException("Invalid API key.");
        var bytes = Encoding.UTF8.GetBytes(key);
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var credential = new Credential
            {
                Type = Generic, TargetName = target, BlobSize = (uint)bytes.Length, Blob = blob,
                Persist = LocalMachine, UserName = "CopperScreen"
            };
            if (!CredWrite(ref credential, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            Array.Clear(bytes);
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            Marshal.FreeHGlobal(blob);
        }
    }

    internal void Forget()
    {
        EnsureAvailable();
        if (!CredDelete(target, Generic, 0))
        {
            var error = Marshal.GetLastWin32Error();
            if (error != NotFound) throw new Win32Exception(error);
        }
    }

    private static void EnsureAvailable()
    {
        if (!IsAvailable) throw new PlatformNotSupportedException();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags, Type;
        public string TargetName;
        public IntPtr Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint BlobSize;
        public IntPtr Blob;
        public uint Persist, AttributeCount;
        public IntPtr Attributes, TargetAlias;
        public string UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr credential);
}
