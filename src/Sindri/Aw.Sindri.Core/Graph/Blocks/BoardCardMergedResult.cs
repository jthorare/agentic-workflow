namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What 'board_card_merge' did.</summary>
/// <param name="Merged">True when the head is merged now.</param>
/// <param name="Pull">The pull request, or empty when it held.</param>
/// <param name="Head">The commit.</param>
/// <param name="By">Who allowed it, or empty when it held.</param>
/// <param name="Reason">Why it held, or empty.</param>
public sealed record BoardCardMergedResult(bool Merged, string Pull, string Head, string By, string Reason);
