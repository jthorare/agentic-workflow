namespace Aw.Sindri.Core.Notes;

/// <summary>The spelling rules of a vault-relative note path (notes page spec §8 E3), the part that needs no disk. The disk checks (symlinked segment, filesystem case, deny globs) come with the note store.</summary>
public static class NotePath
{
    /// <summary>Checks and tidies one vault-relative path.</summary>
    /// <param name="relative">The path as given: parts separated by "/", no leading "/".</param>
    /// <returns>The path without a trailing "/" ("" for the vault root), or null for "..", ".", an absolute path, a drive letter, NUL, a backslash or an empty part.</returns>
    public static string? Normalize(string relative) =>
        throw new NotSupportedException();
}
