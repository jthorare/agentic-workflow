namespace Aw.Sindri.Ui.Api.Context;

/// <summary>What GET /sindri/context/search is asked.</summary>
/// <param name="Q">The words typed in the search box.</param>
/// <param name="Limit">How many hits to return (1 to 200), or null for the server's 50.</param>
/// <param name="Repo">The repo when the profile has several, or null.</param>
internal sealed record ContextSearchQuery(string Q, int? Limit = null, string? Repo = null);
