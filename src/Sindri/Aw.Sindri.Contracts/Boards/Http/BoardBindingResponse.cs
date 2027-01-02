namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Response wrapping a saved or updated board binding (issue 5248).</summary>
public sealed record BoardBindingResponse(BoardBindingRow Binding, long Sequence);
