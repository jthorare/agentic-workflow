namespace Aw.Sindri.Core.Notes;

/// <summary>Reads <c>.obsidian/daily-notes.json</c> (notes page spec §4.2). The file is untrusted: a vault may be a cloned repo or a folder someone else wrote.</summary>
public static class ObsidianDailySettingsReader
{
    /// <summary>The most bytes Sindri reads from the file.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>Takes <c>folder</c>, <c>format</c> and <c>template</c> from the file's bytes and ignores every other key.</summary>
    /// <param name="json">The file's bytes.</param>
    /// <returns>The settings; null when the file is over 64 KiB, is not a JSON object, holds a non-text value for one of the three keys, or one of them escapes the vault ("..", an absolute path, a backslash, NUL).</returns>
    public static ObsidianDailySettings? Parse(ReadOnlySpan<byte> json) =>
        throw new NotSupportedException();
}
