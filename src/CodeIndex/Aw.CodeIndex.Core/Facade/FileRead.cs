namespace Aw.CodeIndex.Core.Facade;

/// <summary>What the index read of one file a caller asked about.</summary>
public enum FileRead
{
    /// <summary>The index holds no row for the file (or the answer does not say).</summary>
    NotIndexed,

    /// <summary>The index read and parsed the file; it may define no symbols.</summary>
    Read,

    /// <summary>The index holds the file but the parser skipped it.</summary>
    ParseSkipped,

    /// <summary>The snapshot left the file out (too large, denied, a symlink, ...) so the index holds no 'files' row for it; <see cref="FileSymbolsEntry.Skip"/> says why.</summary>
    SnapshotSkipped,
}
