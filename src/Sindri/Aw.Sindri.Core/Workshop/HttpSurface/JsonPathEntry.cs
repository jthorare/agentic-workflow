namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>One flattened JSON-path field extracted from an HTTP response for X-Ray or capsule pinning.</summary>
/// <param name="Path">Canonical JSON path starting with '$' (for example '$.orders_count').</param>
/// <param name="Value">Bounded string representation of the field's value.</param>
public sealed record JsonPathEntry(string Path, string Value);
