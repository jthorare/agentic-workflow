namespace Aw.Sindri.Ui.Api.CodeIndex;

/// <summary>One call into a given file from a file outside the given set.</summary>
/// <param name="Callee">The symbol of a given file that is called.</param>
/// <param name="Caller">The symbol outside the set that calls it.</param>
/// <param name="Line">The line in the caller.</param>
/// <param name="Kind">Calls or inherits, as served.</param>
/// <param name="Basis">Syntax or graphify, as served.</param>
/// <param name="Confidence">How sure, as served.</param>
/// <param name="Coverage">Full, partial or unavailable, as served.</param>
internal sealed record CodeFileCallerRow(CodeSymbolHit Callee, CodeSymbolHit Caller, int Line, string Kind, string Basis, string Confidence, string Coverage);
