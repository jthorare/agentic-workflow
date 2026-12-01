namespace Aw.Sindri.Core.Notes;

/// <summary>Fills the daily template for a new day (notes page spec §4.2): Obsidian's {{title}}, {{date:FORMAT}} and {{time}}.</summary>
public static class NoteDailyTemplate
{
    /// <summary>Renders the text of a new daily note.</summary>
    /// <param name="template">The owner's template text, or null or blank for the built-in one (## Today, ## Captured).</param>
    /// <param name="title">The note's title: its file name without ".md".</param>
    /// <param name="date">The day.</param>
    /// <param name="time">The time the note is made.</param>
    /// <returns>The text to write; an unknown variable stays as typed.</returns>
    public static string Render(string? template, string title, DateOnly date, TimeOnly time) =>
        throw new NotSupportedException();
}
