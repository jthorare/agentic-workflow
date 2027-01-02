using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>What the app reads out of a board's outcomes.</summary>
internal static class BoardOutcomesViewExtensions
{
    /// <summary>True when the board asks for proof: only there is a card without one worth a warning.</summary>
    /// <param name="outcomes">The board's outcomes.</param>
    /// <returns>Whether the board merges on proof or needs evidence to close.</returns>
    internal static bool IsGated(this BoardOutcomesView outcomes) =>
        outcomes.AutoMergeProven || outcomes.ClosePolicy is { RequireSweeps: true } or { RequireLiveAppPack: true };
}
