using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Aw.Hooks.Infrastructure;

// On Windows, closing the last job handle also closes descendants holding a pipe open.
internal static partial class ChildJob
{
    internal static unsafe SafeFileHandle? Attach(Process process)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var job = CreateJobObject(0, 0);
        if (job.IsInvalid)
        {
            job.Dispose();
            return null;
        }

        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION begins with two LARGE_INTEGERs and LimitFlags.
        var size = IntPtr.Size == 8 ? 144 : 112;
        var limits = stackalloc byte[144];
        new Span<byte>(limits, 144).Clear();
        *(uint*)(limits + 16) = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (SetInformationJobObject(job, 9, limits, size) != 0 && AssignProcessToJobObject(job, process.SafeHandle) != 0)
        {
            return job;
        }

        job.Dispose();
        return null;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW")]
    private static partial SafeFileHandle CreateJobObject(nint attributes, nint name);

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int SetInformationJobObject(SafeFileHandle job, int type, byte* data, int length);

    [LibraryImport("kernel32.dll")]
    private static partial int AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
}
