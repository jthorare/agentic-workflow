namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>One choice of a filter.</summary>
/// <param name="Value">What the query carries (a team key, an id, a priority number); null leaves the filter off.</param>
/// <param name="Name">The words as served: the choices sort by them.</param>
internal sealed record LinearFilterChoice(string? Value, string Name)
{
    /// <summary>The words the drop-down draws: plain, since a name is Linear's text.</summary>
    public string Text { get; } = UntrustedText.Line(Name);
}
