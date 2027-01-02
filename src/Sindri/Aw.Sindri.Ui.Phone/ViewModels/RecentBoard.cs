using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One board as it was read.</summary>
/// <param name="Board">What Sindri said.</param>
/// <param name="At">When.</param>
internal sealed record RecentBoard(ComposedBoardView Board, DateTimeOffset At)
{
    internal string Id => Board.Board.Id;

    /// <summary>Gets what was worked out about its cards, by the card as served. It goes with the read.</summary>
    internal Dictionary<object, CardLook> Looks { get; } = new(ReferenceEqualityComparer.Instance);
}
