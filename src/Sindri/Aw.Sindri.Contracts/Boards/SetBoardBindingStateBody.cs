namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/boards/{board}/bindings/{binding}/state body.</summary>
public sealed record SetBoardBindingStateBody(bool Paused, bool Disabled);
