using System.Text.Json.Serialization;

namespace Aw.CodeIndex.Core.Similarity;

/// <summary>One new symbol of a diff that repeats an indexed one (issue 4928). The JSON names are /review's finding schema.</summary>
/// <param name="Slug">The stable kebab-case finding key: 'dup-&lt;new&gt;-matches-&lt;existing&gt;'.</param>
/// <param name="Path">The new symbol's file at the head.</param>
/// <param name="Line">The new symbol's first line at the head.</param>
/// <param name="Symbol">The new symbol's qualified name.</param>
/// <param name="ExistingPath">The existing symbol's file at the head.</param>
/// <param name="ExistingLine">The existing symbol's first line at the head.</param>
/// <param name="ExistingSymbol">The existing symbol's qualified name.</param>
/// <param name="Similarity">1 for the same normalized shape, else the estimated Jaccard of the normalized token 3-grams.</param>
/// <param name="Kind">Logic or test.</param>
/// <param name="Severity">Blocking, issue or suggestion.</param>
public sealed record DuplicateFinding(
    [property: JsonPropertyName("id")] string Slug,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("line")] int Line,
    [property: JsonPropertyName("symbol")] string Symbol,
    [property: JsonPropertyName("existing_path")] string ExistingPath,
    [property: JsonPropertyName("existing_line")] int ExistingLine,
    [property: JsonPropertyName("existing_symbol")] string ExistingSymbol,
    [property: JsonPropertyName("similarity")] double Similarity,
    [property: JsonPropertyName("kind")] DuplicateKind Kind,
    [property: JsonPropertyName("severity")] DuplicateSeverity Severity);
