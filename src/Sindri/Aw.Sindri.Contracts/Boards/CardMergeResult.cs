namespace Aw.Sindri.Contracts.Boards;

/// <summary>A merge that happened.</summary>
public sealed record CardMergeResult(string Pull, string Head, bool AlreadyMerged = false);
