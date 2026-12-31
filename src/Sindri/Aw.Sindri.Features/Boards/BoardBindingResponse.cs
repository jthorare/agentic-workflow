using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>Response wrapping a saved or updated board binding (issue 5248).</summary>
internal sealed record BoardBindingResponse(BoardBindingRow Binding, long Sequence);
