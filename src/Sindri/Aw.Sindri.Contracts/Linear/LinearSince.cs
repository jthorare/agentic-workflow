namespace Aw.Sindri.Contracts.Linear;

/// <summary>GET /sindri/linear/since (Linear hub spec §3): what changed since a marker, for the strip under the filter row. A person may read it, and so may an agent session.</summary>
/// <param name="Marker">Pass back as after next time; the app stores it only on Dismiss.</param>
/// <param name="Count">How many changes.</param>
/// <param name="Items">The changes, oldest first.</param>
public sealed record LinearSince(string Marker, int Count, IReadOnlyList<LinearSinceItem> Items);
