using System.Runtime.InteropServices;

namespace TFM_ACCOUNTING.Desktop;

internal static class WindowsCredentials
{
    public static string? ReadSecret(string target)
    {
        if (!CredRead(target, 1, 0, out var pointer)) return null;
        try
        {
            var credential = Marshal.PtrToStructure<WindowsCredential>(pointer);
            return credential.SecretSize == 0 ? null : Marshal.PtrToStringUni(credential.Secret, checked((int)credential.SecretSize / 2));
        }
        finally { CredFree(pointer); }
    }

    public static bool Exists(string target)
    {
        if (!CredRead(target, 1, 0, out var pointer)) return false;
        CredFree(pointer);
        return true;
    }

    public static bool Save(string target, string name, string key)
    {
        var secret = Marshal.StringToCoTaskMemUni(key);
        try
        {
            var credential = new WindowsCredential
            {
                Type = 1, TargetName = target, UserName = name, Persist = 2,
                SecretSize = checked((uint)key.Length * 2), Secret = secret
            };
            return CredWrite(ref credential, 0) && Exists(target);
        }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(secret); }
    }

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWrite(ref WindowsCredential credential, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll")]
    internal static extern void CredFree(IntPtr credential);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WindowsCredential
    {
        public uint Flags;
        public uint Type;
        public string? TargetName;
        public IntPtr Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint SecretSize;
        public IntPtr Secret;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public string? UserName;
    }
}

