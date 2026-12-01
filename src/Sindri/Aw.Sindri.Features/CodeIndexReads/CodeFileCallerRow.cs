using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;

namespace Aw.Sindri.Features.CodeIndexReads;

/// <summary>One call into a given file from a file outside the given set.</summary>
/// <param name="Callee">The symbol of a given file that is called.</param>
/// <param name="Caller">The symbol outside the set that calls it; its File is never one of the given paths.</param>
/// <param name="Line">The line in the caller.</param>
/// <param name="Kind">Calls or inherits.</param>
/// <param name="Basis">Syntax or graphify; read it beside a 'likely' confidence.</param>
/// <param name="Confidence">How sure.</param>
/// <param name="Coverage">Full for C#, partial for a graphify language, unavailable for an unmeasured one.</param>
public sealed record CodeFileCallerRow(SymbolHit Callee, SymbolHit Caller, int Line, EdgeKind Kind, EdgeBasis Basis, Confidence Confidence, Coverage Coverage)
{
    /// <summary>The row for an edge into <paramref name="callee"/> whose far end is <paramref name="caller"/>.</summary>
    /// <param name="callee">The called symbol.</param>
    /// <param name="caller">The calling symbol.</param>
    /// <param name="edge">The edge.</param>
    /// <returns>The row.</returns>
    internal static CodeFileCallerRow From(SymbolHit callee, SymbolHit caller, CallEdge edge)
    {
        ArgumentNullException.ThrowIfNull(edge);
        return new(callee, caller, edge.Line, edge.Kind, edge.Basis, edge.Confidence, edge.Coverage);
    }
}
