using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// Opens the file behind a proof. An agent's program can write that file, so only a picture is opened; any other passive file is shown in the file browser, and everything else is refused.
/// </summary>
internal static class SafeEvidenceOpener
{
    private static readonly string[] _pictures = [".png", ".jpg", ".jpeg", ".webp"];
    private static readonly string[] _texts = [".json", ".md", ".txt", ".log"];

    /// <summary>Opens or shows the file, or records on <paramref name="launch"/> why not.</summary>
    /// <param name="launch">Hands the file to the system and keeps the answer.</param>
    /// <param name="evidence">Where the file is.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the system took it.</returns>
    internal static async Task<bool> Open(LinkLaunch launch, ProofEvidenceView evidence, CancellationToken cancellationToken)
    {
        if (evidence.Path is not { } path)
        {
            launch.Record(opened: false, Labels.OutcomePruned);
            return false;
        }

        if (Refusal(evidence.Root, path) is { } why)
        {
            launch.Record(opened: false, why);
            return false;
        }

        return Is(_pictures, path)
            ? await launch.OpenPath(path, cancellationToken).ConfigureAwait(true)
            : await launch.Reveal(path).ConfigureAwait(true);
    }

    /// <summary>Why the file is not opened, or null when it may be.</summary>
    /// <param name="root">The folder of the proof's files.</param>
    /// <param name="path">The file.</param>
    /// <returns>The sentence to show, or null.</returns>
    internal static string? Refusal(string root, string path) =>
        !Is(_pictures, path) && !Is(_texts, path) ? Labels.EvidenceKindRefused(BoardText.Clean(Path.GetExtension(path)))
        : !Inside(root, path) ? Labels.EvidenceOutside
        : !File.Exists(path) ? Labels.FileNotOnMachine
        : HasLink(root, path) ? Labels.EvidenceOutside
        : null;

    private static bool Is(string[] kinds, string path) => kinds.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    // why the path must already be its own full form: a '..' in it would leave the folder after the check
    private static bool Inside(string root, string path) =>
        Path.IsPathFullyQualified(root) && Path.IsPathFullyQualified(path)
        && string.Equals(path, Path.GetFullPath(path), StringComparison.Ordinal)
        && path.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static bool HasLink(string root, string path)
    {
        var stop = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        for (var part = path; part is not null && part.Length >= stop.Length; part = Path.GetDirectoryName(part))
        {
            if (File.GetAttributes(part).HasFlag(FileAttributes.ReparsePoint))
            {
                return true;
            }
        }

        return false;
    }
}
