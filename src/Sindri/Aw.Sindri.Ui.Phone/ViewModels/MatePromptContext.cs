namespace Aw.Sindri.Ui.Phone.ViewModels;

internal sealed record MatePromptContext(string Prompt, string? BoardId = null, string? CardId = null)
{
    /// <summary>Gets a value indicating whether the text is the person's own, so it goes under what is typed already and isn't dropped.</summary>
    internal bool Keeps { get; init; }
}
