namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>One card the Run now form offers.</summary>
/// <param name="Id">The card's id, which goes into the payload.</param>
/// <param name="Text">The card's title, its issue and its board.</param>
internal sealed record RunCardChoice(string Id, string Text)
{
    /// <inheritdoc/>
    public override string ToString() => Text;
}
