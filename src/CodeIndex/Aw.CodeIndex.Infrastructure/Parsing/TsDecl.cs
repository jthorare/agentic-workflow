using Aw.CodeIndex.Core.Model;

namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>A declaration the finder located, as token indexes into the file.</summary>
internal sealed record TsDecl
{
    public required string Name { get; init; }

    /// <summary>The qualified name of what the declaration sits in; empty at the top of the file.</summary>
    public string Container { get; init; } = string.Empty;

    public required SymbolKind Kind { get; init; }

    /// <summary>The first token, 'export' included.</summary>
    public required int Start { get; init; }

    /// <summary>The first token after 'export', 'default' and 'declare': the shape starts here, so an exported copy of a helper still matches.</summary>
    public required int Core { get; init; }

    /// <summary>The last token, inclusive.</summary>
    public required int End { get; init; }

    /// <summary>The last token of the signature, inclusive.</summary>
    public required int HeadEnd { get; init; }

    /// <summary>The '(' of the parameters, or -1 for a class or an arrow with one bare parameter.</summary>
    public int ParamsOpen { get; init; } = -1;

    /// <summary>The token of the one bare parameter of 'x => ...', or -1.</summary>
    public int BareParam { get; init; } = -1;

    public bool Exported { get; init; }

    public bool Callable { get; init; } = true;

    /// <summary>Token indexes of the base types a class names.</summary>
    public IReadOnlyList<int> Bases { get; init; } = [];
}
