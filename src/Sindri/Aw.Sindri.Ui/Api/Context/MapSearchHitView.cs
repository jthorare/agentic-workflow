namespace Aw.Sindri.Ui.Api.Context;

/// <summary>One ranked match of GET /sindri/context/search.</summary>
/// <param name="Key">The item's key.</param>
/// <param name="Kind">The item's kind (feature, code, record and so on).</param>
/// <param name="Label">What the item is called.</param>
/// <param name="Repo">The repo it belongs to, or null.</param>
/// <param name="Area">The area (feature) it sits in.</param>
/// <param name="Score">The rank score, higher is better.</param>
/// <param name="Matched">Which field matched (title, path, body and so on).</param>
/// <param name="Snippet">The matching text.</param>
/// <param name="Trust">Whether the text is the owner's own (trusted) or fenced (untrusted).</param>
internal sealed record MapSearchHitView(string Key, string Kind, string Label, string? Repo, string Area, double Score, string Matched, string Snippet, string Trust);
