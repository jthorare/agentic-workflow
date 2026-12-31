namespace Aw.Sindri.Contracts.Boards;

/// <summary>A press on Merge (POST /sindri/board-cards/merge).</summary>
public sealed record CardMergeBody(string Card, string Head, string RequestId, string Pull, string Base, bool Unreviewed = false);
