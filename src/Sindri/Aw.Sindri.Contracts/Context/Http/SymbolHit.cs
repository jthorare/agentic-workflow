using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A name search hit from the code index, including its declaration and source location.</summary>
public sealed record SymbolHit(SymbolRef Ref, SymbolKind Kind, string Name, string File, int StartLine, int EndLine, string Signature, bool Exported)
{
    /// <summary>Whether to treat the file content as untrusted.</summary>
    public bool Untrusted { get; init; } = true;
}
