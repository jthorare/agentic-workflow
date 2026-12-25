namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The memory a new process can get without swapping, in bytes; null when it can't be read, and then nothing is held.</summary>
internal static class FreeMemory
{
    public static long? FromMemInfo(string meminfo) => throw new NotSupportedException();

    public static long? FromVmStat(string vmStat) => throw new NotSupportedException();
}
