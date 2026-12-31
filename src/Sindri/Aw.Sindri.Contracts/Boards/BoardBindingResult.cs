namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/boards/{board}/bindings and /state response.</summary>
public sealed record BoardBindingResult(BoardBindingRowView? Binding, long Sequence = 0);
