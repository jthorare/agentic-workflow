namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>A merge that happened.</summary>
internal sealed record CardMergeResult(string Pull, string Head, bool AlreadyMerged = false);
