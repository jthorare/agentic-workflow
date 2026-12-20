using Aw.CodeIndex.Core.Model;

namespace Aw.CodeIndex.Core.Graph;

/// <summary>The files a parser already covers and the symbols it stored for them: the graph layer leaves their rows alone and only maps its nodes onto them.</summary>
/// <param name="Files">Paths stored as parsed.</param>
/// <param name="Symbols">The parser's symbols of those files.</param>
public sealed record ParsedCover(IReadOnlySet<string> Files, IReadOnlyList<ResolutionSymbol> Symbols)
{
    /// <summary>No file is covered: every graph-language file belongs to the graph layer.</summary>
    public static ParsedCover None { get; } = new(new HashSet<string>(StringComparer.Ordinal), []);
}
