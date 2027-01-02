using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>An edge as an answer shows it.</summary>
/// <param name="From">The source node.</param>
/// <param name="Type">The type.</param>
/// <param name="To">The target node.</param>
/// <param name="Provenance">Who produced it.</param>
/// <param name="Confirmed">True when a human confirmed it.</param>
/// <param name="Trust">Whether it can be trusted.</param>
/// <param name="Order">Its position in a flow ('step-of'), or null.</param>
/// <param name="Count">A roll-up edge's count of file pairs (or files), otherwise null.</param>
/// <param name="Example">A roll-up edge's first cited pair or file as repo-relative paths ('a/b1.ts -> c/o1.ts'), otherwise null.</param>
public sealed record EdgeFact(
    NodeKey From,
    EdgeType Type,
    NodeKey To,
    Provenance Provenance,
    bool Confirmed,
    Trust Trust,
    int? Order = null,
    int? Count = null,
    string? Example = null);
