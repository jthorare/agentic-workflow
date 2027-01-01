using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>What each tab showed last of each saved computer, in the phone's protected files.</summary>
#pragma warning disable MA0182 // why: only the tests use it until the tabs do, in the next commit
internal sealed class SnapshotCache
#pragma warning restore MA0182
{
    internal const int MaxBytes = 2 * 1024 * 1024;

    private readonly IProtectedFiles? _files;

    internal SnapshotCache(IProtectedFiles? files)
    {
        _files = files;
    }

    internal Action<string?>? Wiped { get; set; }

    internal int Turn => _files is null ? 0 : throw new NotSupportedException();

    internal bool Has<T>(string computer)
        where T : class, ISnapshot => throw new NotSupportedException();

    internal T? Read<T>(string computer)
        where T : class, ISnapshot => throw new NotSupportedException();

    internal Task Keep<T>(string computer, T value, int turn)
        where T : class, ISnapshot => throw new NotSupportedException();

    internal Task Flush() => throw new NotSupportedException();

    internal void Wipe(string computer) => throw new NotSupportedException();

    internal void WipeAll() => throw new NotSupportedException();

    internal void KeepOnly(IEnumerable<string> computers) => throw new NotSupportedException();
}
