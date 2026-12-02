using System.Runtime.InteropServices;

namespace MyDmsVn.Client.Platform;

// HOME and XDG are process configuration. The journal instead follows the effective OS user.
internal static class UnixAccountHome
{
    internal static string Read()
    {
        for (int size = 4096; size <= 1_048_576; size *= 2)
        {
            var scratch = Marshal.AllocHGlobal(size);
            try
            {
                int error;
                IntPtr found;
                IntPtr directory;
                if (OperatingSystem.IsMacOS())
                {
                    error = GetDarwinUser(GetDarwinEffectiveUserId(), out var user, scratch, (nuint)size, out found);
                    directory = user.Directory;
                }
                else
                {
                    error = GetLinuxUser(GetLinuxEffectiveUserId(), out var user, scratch, (nuint)size, out found);
                    directory = user.Directory;
                }

                const int rangeError = 34;
                if (error == rangeError) continue;
                if (error == 0 && found != IntPtr.Zero && Marshal.PtrToStringUTF8(directory) is { Length: > 0 } home)
                    return home;
                break;
            }
            finally
            {
                Marshal.FreeHGlobal(scratch);
            }
        }

        throw new InvalidOperationException("The OS owner has no account home directory for the pending journal.");
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetLinuxEffectiveUserId();

    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "geteuid")]
    private static extern uint GetDarwinEffectiveUserId();

    [DllImport("libc", EntryPoint = "getpwuid_r")]
    private static extern int GetLinuxUser(uint uid, out LinuxPasswd user, IntPtr buffer, nuint length, out IntPtr result);

    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "getpwuid_r")]
    private static extern int GetDarwinUser(uint uid, out DarwinPasswd user, IntPtr buffer, nuint length, out IntPtr result);

    [StructLayout(LayoutKind.Sequential)]
    private struct LinuxPasswd
    {
        public IntPtr Name;
        public IntPtr Password;
        public uint Uid;
        public uint Gid;
        public IntPtr Gecos;
        public IntPtr Directory;
        public IntPtr Shell;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DarwinPasswd
    {
        public IntPtr Name;
        public IntPtr Password;
        public uint Uid;
        public uint Gid;
        public long Change;
        public IntPtr Class;
        public IntPtr Gecos;
        public IntPtr Directory;
        public IntPtr Shell;
        public long Expire;
        public int Fields;
    }
}
