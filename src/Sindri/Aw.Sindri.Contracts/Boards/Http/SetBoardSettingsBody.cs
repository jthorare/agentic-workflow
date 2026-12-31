namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>SetBoardSettingsBody on the HTTP API.</summary>
public sealed record SetBoardSettingsBody(bool? AutoMove = null, int? MaxConcurrentAgents = null);
