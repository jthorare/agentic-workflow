namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>POST /sindri/boards/{board}/bindings and /state response.</summary>
internal sealed record BoardBindingResult(BoardBindingRowView? Binding, long Sequence = 0);
