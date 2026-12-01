namespace Aw.CodeIndex.Core.Model;

/// <summary>
/// The words the structure step stores in <see cref="FileRecord.Skip"/> besides the parser's own (too-deep, too-many-symbols,
/// too-many-call-sites, timeout; spec §4.2 'files.skip').
/// </summary>
public static class FileSkipWords
{
    /// <summary>The blob crashed the parser before and sits on the parse quarantine list.</summary>
    public const string Quarantined = "quarantined";

    /// <summary>The blob is not in the object store, so there was nothing to parse.</summary>
    public const string BlobMissing = "blob-missing";

    /// <summary>No parser handles the path (a TypeScript file today): not a skip, the file is simply not read by a parser.</summary>
    public const string NoParser = "no-parser";

    /// <summary>The parser failed on this file in a way it did not expect.</summary>
    public const string ParserFailed = "parser-failed";
}
