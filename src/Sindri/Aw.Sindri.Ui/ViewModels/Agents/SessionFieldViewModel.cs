namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>One labelled value of the session sheet. Its name keeps the visible words, so what is read is what is shown.</summary>
/// <param name="Label">The label ("Pane").</param>
/// <param name="Value">The value as served or as the sheet words it.</param>
internal sealed record SessionFieldViewModel(string Label, string Value)
{
    /// <summary>Only paths and identifiers use the fixed-width face.</summary>
    public bool IsIdentifier => Label is Labels.CellProcess or Labels.SheetLaunch or Labels.SheetInstance or Labels.SheetWorktree or Labels.SheetPane or Labels.SheetSocket;

    /// <summary>The accessible name: "Pane: %3".</summary>
    public string Name => Label + ": " + Value;
}
