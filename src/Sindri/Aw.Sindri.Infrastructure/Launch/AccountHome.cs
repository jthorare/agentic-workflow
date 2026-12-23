using System.Runtime.InteropServices;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The account's home folder from the password database. $HOME is not asked: a scratch run changes it, and its tmux sockets are still the account's.</summary>
internal static partial class AccountHome
{
    // why: the offset of pw_dir in 'struct passwd' on 64-bit glibc and on macOS, which has three more fields before it
    private const int LinuxDirectory = 32;
    private const int MacDirectory = 48;

    /// <summary>The folder, or null when it can't be read.</summary>
    internal static string? Read()
    {
        if (!Environment.Is64BitProcess || OwnUid.Read() is var uid && uid < 0)
        {
            return null;
        }

        var entry = GetPwUid((uint)uid);
        if (entry == 0)
        {
            return null;
        }

        var folder = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(entry, OperatingSystem.IsMacOS() ? MacDirectory : LinuxDirectory));
        return string.IsNullOrEmpty(folder) ? null : folder;
    }

    [LibraryImport("libc", EntryPoint = "getpwuid")]
    private static partial nint GetPwUid(uint uid);
}
