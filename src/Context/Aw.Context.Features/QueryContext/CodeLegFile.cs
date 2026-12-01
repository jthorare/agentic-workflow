namespace Aw.Context.Features.QueryContext;

/// <summary>One file the code leg found for a question: its repo-relative path and the short reason it matched.</summary>
/// <param name="Path">The repo-relative path.</param>
/// <param name="Why">What matched ("symbol EventCatalog matches 'event'", "path matches 'profile'").</param>
internal sealed record CodeLegFile(string Path, string Why);
