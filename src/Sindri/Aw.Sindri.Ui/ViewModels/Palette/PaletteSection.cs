namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>A palette section with its matching entries.</summary>
/// <param name="Heading">"Actions", "Go to" or "Sindri".</param>
/// <param name="Entries">Its entries.</param>
internal sealed record PaletteSection(string Heading, IReadOnlyList<PaletteEntry> Entries)
{
    /// <summary>Why the section has no rows: its source could not be read; empty otherwise.</summary>
    public string Note { get; init; } = string.Empty;

    /// <summary>True when it says so.</summary>
    public bool HasNote => Note.Length > 0;
}
