using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.Boards;

/// <summary>Inputs for <see cref="BoardLiveSessions.Resolve"/>.</summary>
internal sealed record BoardLiveSessionInputs(
    BoardRow Board,
    IReadOnlyList<BoardCardRow> BoardCards,
    IReadOnlyList<KeyValuePair<string, ReviewPull>> UnboundPrs,
    LocalWork Local,
    IReadOnlyList<RepoEntry> Repos,
    IReadOnlySet<string>? Clones = null)
{
    /// <summary>The names of the agents the board's cards started (<see cref="CardLaunches"/>): a session under one of them is on this board already.</summary>
    public IReadOnlySet<string> Launched { get; init; } = new HashSet<string>(StringComparer.Ordinal);
}
