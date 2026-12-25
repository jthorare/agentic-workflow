using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>The command palette (<see cref="CommandPaletteViewModel"/>, continued): its Sindri and Go to sections' fixed rows.</summary>
internal sealed partial class CommandPaletteViewModel
{
    // The Sindri section's catalog rows, in its order.
    private static readonly string[] _sindri = ["RebuildViews", "StopProcess"];

    // §8's G-chords (and the Settings key of this system), by page.
    private static readonly (PageId Page, string Key)[] _pages =
    [
        (PageId.Home, "G H"), (PageId.Projects, "G P"), (PageId.Work, "G Q"), (PageId.Context, "G C"), (PageId.Agents, "G A"),
        (PageId.System, "G ."), (PageId.Reviews, "G V"), (PageId.Jobs, "G J"), (PageId.Connections, "G O"), (PageId.Memory, "G M"), (PageId.Workflows, "G W"), (PageId.Resources, "G R"), (PageId.Worktrees, ""), (PageId.Settings, Labels.SettingsKey),
    ];

    internal void RefreshDynamic()
    {
        if (!IsOpen) { return; }
        _dynamic = ProjectEntries?.Invoke() ?? ([], []);
        Refilter();
    }

    private IEnumerable<PaletteSection> WithDynamic(IReadOnlyList<PaletteSection> sections)
    {
        if (_dynamic.Actions.Count == 0 && _dynamic.GoTo.Count == 0) { return sections; }
        return sections.Select(s =>
            string.Equals(s.Heading, Labels.PaletteActions, StringComparison.Ordinal) && _dynamic.Actions.Count > 0 ? s with { Entries = [.. s.Entries, .. _dynamic.Actions] }
            : string.Equals(s.Heading, Labels.PaletteGoTo, StringComparison.Ordinal) && _dynamic.GoTo.Count > 0 ? s with { Entries = [.. s.Entries, .. _dynamic.GoTo] }
            : s);
    }
}
