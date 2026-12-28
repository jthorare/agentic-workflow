namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>A live session that already works on what the New agent form names.</summary>
/// <param name="Ref">The session's address, provider/id.</param>
/// <param name="Detail">What it is on, the agent and its state.</param>
/// <param name="Title">The session's title.</param>
internal sealed record SimilarSessionRow(string Ref, string Detail, string Title)
{
    /// <summary>The row's words for a screen reader.</summary>
    public string Spoken => Detail + ", " + Title;
}
