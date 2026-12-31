namespace Aw.Sindri.Infrastructure;

/// <summary>
/// Reads a checkout's '.git' with no git process: a folder, or a file whose one line names the folder ('gitdir: PATH', a linked worktree, a submodule or a separate git folder). The one reader of that file,
/// as strict as git: the space after the colon must be there. What it names is only a claim, because anyone can write such a file. An unreadable file throws.
/// </summary>
internal static class DotGit
{
    private const string Prefix = "gitdir: ";

    /// <summary>The git folder of the checkout at <paramref name="checkout"/>: its '.git' folder, or the folder its '.git' file names.</summary>
    /// <param name="checkout">The checkout's folder.</param>
    /// <returns>The folder, or null when there is no '.git' or its text names none.</returns>
    internal static string? Folder(string checkout) =>
        Path.Combine(checkout, ".git") is var git && Directory.Exists(git) ? git : Named(checkout);

    /// <summary>The folder that the '.git' file of <paramref name="checkout"/> names.</summary>
    /// <param name="checkout">The checkout's folder.</param>
    /// <returns>The full path, or null when '.git' is no file or its text names none.</returns>
    internal static string? Named(string checkout)
    {
        var file = Path.Combine(checkout, ".git");
        return File.Exists(file) && File.ReadAllText(file).Trim() is var text && text.StartsWith(Prefix, StringComparison.Ordinal) ? Path.GetFullPath(text[Prefix.Length..], checkout) : null;
    }
}
