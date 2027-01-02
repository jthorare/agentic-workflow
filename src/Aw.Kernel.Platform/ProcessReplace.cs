using System.Runtime.InteropServices;

namespace Aw.Kernel.Platform;

/// <summary>Replaces the running process with another program.</summary>
public static partial class ProcessReplace
{
    /// <summary>execv: the process keeps its pid, open terminal and environment. On success it never returns.</summary>
    /// <param name="program">The program's path. PATH is not searched.</param>
    /// <param name="arguments">Its arguments, without the program itself.</param>
    /// <returns>Why the program couldn't be run.</returns>
    public static string With(string program, string[] arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(program);
        ArgumentNullException.ThrowIfNull(arguments);
        _ = Execute(program, [program, .. arguments, null]);
        return Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError());
    }

    [LibraryImport("libc", EntryPoint = "execv", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Execute(string program, string?[] arguments);
}
