namespace Aw.CodeIndex.Core.Facade;

/// <summary>Why the index skipped a file.</summary>
/// <param name="Reason">The reason word: a snapshot reason (too-large, denied, symlink, submodule, unsafe-path, missing) or a parse reason (too-deep, too-many-symbols, too-many-call-sites, timeout, parser-failed, quarantined, blob-missing).</param>
/// <param name="Bytes">The file's size in bytes when the index knows it (set for a snapshot skip); null otherwise.</param>
public sealed record FileSkip(string Reason, long? Bytes);
