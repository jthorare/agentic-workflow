using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Collects the live tmux-backed panes and external non-tmux Rex panes for a board's Wall sync (boards spec PR 12).</summary>
internal sealed class BoardWallCollector(IViewReader views, ISessionSnapshot snapshot, IFleetStates fleet, IApprovedProfile approvals, IRepoOrigins? origins = null)
{
    internal async ValueTask<Result<RexWallSyncPlan>> Collect(BoardId boardId, bool rebuild, CancellationToken cancellationToken)
    {
        var board = await views.Get<BoardRow>(ViewNames.Boards, boardId.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        if (board.Value is not { Archived: false })
        {
            return SindriErrors.BoardNotFound.With($"No board {boardId.Value} (sindri board list shows them)");
        }

        var sessionName = RexWallRatios.SessionNameFor(board.Value.Id.Value);
        if (sessionName is null)
        {
            return SindriErrors.InvalidInput.With($"'{boardId.Value}' is not a valid Rex wall session name");
        }

        var repos = await RepoPaths(cancellationToken).ConfigureAwait(false);
        var clone = board.Value.Repo is { } name && origins is not null ? GitHubPlaces.CloneOf(name, repos, origins) : null;
        var cwd = RepoCwd(board.Value.Repo, clone, repos);
        var panes = await PanesFor(board.Value, clone, cancellationToken).ConfigureAwait(false);
        if (panes.IsError)
        {
            return panes.Error;
        }

        var tmux = panes.Value.Where(static p => p.IsTmuxBacked).ToList();
        var external = panes.Value.Where(static p => p.IsExternalRex).ToList();
        return new RexWallSyncPlan(sessionName, cwd, rebuild, tmux, external);
    }

    private async ValueTask<Result<List<RexWallPane>>> PanesFor(BoardRow board, string? clone, CancellationToken cancellationToken)
    {
        if (snapshot.Current is not { } current)
        {
            return new List<RexWallPane>();
        }

        var links = await views.List<SessionLinkRow>(ViewNames.SessionLinks, cancellationToken).ConfigureAwait(false);
        if (links.IsError)
        {
            return links.Error;
        }

        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var linked = BoardSessionScope.LinkedSessions(board, cards.Value, links.Value);
        var rexBySession = ReadRexBlocks(fleet, current, cancellationToken);
        var sessions = current.Sessions
            .Where(s => BoardSessionScope.Matches(s, board, linked, clone))
            .OrderBy(static s => s.Ref.ToString(), StringComparer.Ordinal)
            .Select(s => ToPane(s, rexBySession))
            .ToList();
        return sessions;
    }

    internal static bool MatchesRepo(string? repoName, string boardRepo) => BoardSessionScope.MatchesRepo(repoName, boardRepo);

    private static RexWallPane ToPane(ObservedSession session, Dictionary<string, string> rexBySession)
    {
        var rex = session.Host.RexBlock ?? rexBySession.GetValueOrDefault(session.Ref.Id.Value);
        var tmux = session.Host.Tmux;
        return new RexWallPane(session.Ref.ToString(), tmux?.Socket, tmux?.Session, rex, session.Cwd);
    }

    internal static Dictionary<string, string> ReadRexBlocks(IFleetStates fleet, SessionSnapshot? current, CancellationToken cancellationToken)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (current is null)
        {
            return map;
        }

        var read = fleet.Read(cancellationToken);
        if (read.IsError)
        {
            return map;
        }

        var live = current.Sessions.Select(static s => s.Ref).ToHashSet();
        foreach (var file in read.Value.Where(f => f.State != HookState.Ended && live.Contains(new SessionRef(f.Provider, f.Session))))
        {
            if (file.Env.TryGetValue("REX_BLOCK", out var block) && RexBlockId.IsValid(block))
            {
                map[file.Session.Value] = block;
            }
        }

        return map;
    }

    private async ValueTask<Dictionary<string, string>> RepoPaths(CancellationToken cancellationToken)
    {
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        var repos = approved.IsSuccess && approved.Value is { } loaded ? loaded.Profile.Repos ?? [] : [];
        return repos.ToDictionary(static r => r.Name, static r => r.Path, StringComparer.OrdinalIgnoreCase);
    }

    private string RepoCwd(string? repoName, string? clone, Dictionary<string, string> repos)
    {
        if (repoName is not null)
        {
            var name = clone ?? repos.Keys.FirstOrDefault(r => MatchesRepo(r, repoName));
            if (name is not null && repos.GetValueOrDefault(name) is { Length: > 0 } path)
            {
                return path;
            }
        }

        return snapshot.Current?.Sessions.Select(static s => s.Cwd).FirstOrDefault(static c => !string.IsNullOrWhiteSpace(c)) ?? "/";
    }
}
