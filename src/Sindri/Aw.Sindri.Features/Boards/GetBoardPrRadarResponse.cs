using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The open PRs left behind, most idle first.</summary>
/// <param name="AsOf">How fresh the views are.</param>
/// <param name="Prs">The PRs with a radar bucket; hands-off cards are left out.</param>
public sealed record GetBoardPrRadarResponse(AsOf AsOf, IReadOnlyList<BoardPrRadarEntry> Prs);
