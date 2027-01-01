namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>The files a person marked as viewed in one commit of one pull request.</summary>
/// <param name="Key">"owner/name#42@sha".</param>
/// <param name="Paths">The files.</param>
internal sealed record KeptViewed(string Key, IReadOnlyList<string> Paths);
