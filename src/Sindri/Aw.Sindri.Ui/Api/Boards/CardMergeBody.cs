namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>A press on Merge (POST /sindri/board-cards/merge).</summary>
internal sealed record CardMergeBody(string Card, string Head, string RequestId, string Pull, string Base, bool Unreviewed = false);
