namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>A piece of work a text names: an issue or pull request number, or a tracker key.</summary>
/// <param name="Repo">'owner/name' when the text says it; else null.</param>
/// <param name="Number">The issue or pull request number; 0 for a tracker key.</param>
/// <param name="Key">The tracker key ('ABC-12'); else null.</param>
internal sealed record TicketRef(string? Repo, int Number, string? Key)
{
    /// <summary>The words for it.</summary>
    internal string Text => Key ?? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Repo}#{Number}");
}
