namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>POST /sindri/boards/{board}/bindings/{binding}/state body.</summary>
internal sealed record SetBoardBindingStateBody(bool Paused, bool Disabled);
