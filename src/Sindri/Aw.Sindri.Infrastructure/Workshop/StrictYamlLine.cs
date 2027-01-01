namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>One non-blank, non-comment line prepared for <see cref="StrictYamlReader"/>.</summary>
/// <param name="Number">1-based line number in the source document.</param>
/// <param name="Indent">Leading space count.</param>
/// <param name="Content">The line text after leading indentation.</param>
internal sealed record StrictYamlLine(int Number, int Indent, string Content);
