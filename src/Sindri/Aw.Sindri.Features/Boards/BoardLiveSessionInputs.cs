using Aw.Sindri.Core.Boards;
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
    IReadOnlySet<string>? Clones = null);
