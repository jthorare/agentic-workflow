namespace Aw.Sindri.Core.Notes;

/// <summary>The three keys Sindri takes from a vault's <c>.obsidian/daily-notes.json</c> (notes page spec §4.2).</summary>
/// <param name="folder">Where Obsidian keeps daily notes, or null.</param>
/// <param name="format">Obsidian's (moment.js) date format of the file name, or null.</param>
/// <param name="template">The template note, or null.</param>
public sealed class ObsidianDailySettings(string? folder, string? format, string? template)
{
    /// <summary>Gets where Obsidian keeps daily notes, or null.</summary>
    public string? Folder { get; } = folder;

    /// <summary>Gets Obsidian's date format of the file name, or null.</summary>
    public string? Format { get; } = format;

    /// <summary>Gets the template note, or null.</summary>
    public string? Template { get; } = template;
}
