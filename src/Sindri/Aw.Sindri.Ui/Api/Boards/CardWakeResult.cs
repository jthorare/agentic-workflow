namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>What became of a wake.</summary>
internal sealed record CardWakeResult(string RequestId = "", string Outcome = "", string? Note = null, string? Warning = null);
