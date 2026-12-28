namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>A live session that already works on what the New agent form names. The same session keeps its row while its words change, so a focused button stays.</summary>
/// <param name="reference">The session's address, provider/id.</param>
/// <param name="detail">What it is on, the agent and its state.</param>
/// <param name="title">The session's title.</param>
internal sealed class SimilarSessionRow(string reference, string detail, string title) : ObservableObject
{
    /// <summary>The session's address, provider/id.</summary>
    public string Ref { get; } = reference;

    /// <summary>What it is on, the agent and its state.</summary>
    public string Detail { get; private set => Set(ref field, value); } = detail;

    /// <summary>The session's title.</summary>
    public string Title { get; private set => Set(ref field, value); } = title;

    /// <summary>The row's words for a screen reader.</summary>
    public string Spoken => Detail + ", " + Title;

    /// <summary>Takes what a newer read says of the same session.</summary>
    /// <param name="fresh">The newer row.</param>
    internal void Take(SimilarSessionRow fresh)
    {
        (Detail, Title) = (fresh.Detail, fresh.Title);
        OnChanged(nameof(Spoken));
    }
}
