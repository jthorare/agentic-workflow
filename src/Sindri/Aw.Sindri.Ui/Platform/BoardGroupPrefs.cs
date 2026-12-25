namespace Aw.Sindri.Ui.Platform;

/// <summary>The board's Linear project grouping toggle and folded group keys (issue 5253).</summary>
/// <param name="ByProject">True when the board groups cards under their Linear project.</param>
/// <param name="Folded">Folded group keys ('&lt;board&gt;|&lt;project-key-or-ungrouped&gt;'), capped at <see cref="MaxFolded"/>.</param>
internal sealed record BoardGroupPrefs(bool ByProject = false, IReadOnlyList<string>? Folded = null)
{
    internal const int MaxFolded = 500;

    internal BoardGroupPrefs Clamp() => new(
        ByProject,
        [.. (Folded ?? []).Where(static k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal).Take(MaxFolded)]);

    internal static bool Same(BoardGroupPrefs? a, BoardGroupPrefs? b)
    {
        var (x, y) = (a ?? new BoardGroupPrefs(), b ?? new BoardGroupPrefs());
        return x.ByProject == y.ByProject && (x.Folded ?? []).SequenceEqual(y.Folded ?? [], StringComparer.Ordinal);
    }
}
