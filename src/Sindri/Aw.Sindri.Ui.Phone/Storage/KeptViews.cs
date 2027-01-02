namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>The viewed marks of one computer's pull requests.</summary>
/// <param name="Pulls">The commits, the one marked last first.</param>
internal sealed record KeptViews(IReadOnlyList<KeptViewed> Pulls);
