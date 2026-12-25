namespace Aw.Sindri.Ui.Platform;

/// <summary>The board's Linear project grouping toggle and folded group keys (issue 5253).</summary>
internal sealed record BoardGroupPrefs(bool ByProject = false, IReadOnlyList<string>? Folded = null)
{
    internal const int MaxFolded = 500;

    internal BoardGroupPrefs Clamp() => new(ByProject, [.. (Folded ?? []).Where(static k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal).Take(MaxFolded)]);

    internal static bool Same(BoardGroupPrefs? a, BoardGroupPrefs? b) =>
        (a?.ByProject ?? false) == (b?.ByProject ?? false) && (a?.Folded ?? []).SequenceEqual(b?.Folded ?? [], StringComparer.Ordinal);
}
