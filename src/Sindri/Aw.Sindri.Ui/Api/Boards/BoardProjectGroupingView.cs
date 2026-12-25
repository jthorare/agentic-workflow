namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Cards already on a board grouped under their stable Linear project key (issue 5253).</summary>
internal sealed record BoardProjectGroupingView(
    IReadOnlyList<BoardProjectGroupView>? Groups,
    bool Stale,
    BoardSourceView? Linear = null,
    string? StaleReason = null);
