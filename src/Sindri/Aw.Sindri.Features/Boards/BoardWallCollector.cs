using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Collects the live tmux-backed panes and external non-tmux Rex panes for a board's Wall sync (boards spec PR 12).</summary>
internal sealed class BoardWallCollector(IViewReader views, ISessionSnapshot snapshot, IFleetStates fleet, IApprovedProfile approvals)
{
    internal async ValueTask<Result<RexWallSyncPlan>> Collect(BoardId boardId, bool rebuild, CancellationToken cancellationToken)
    {
        var board = await views.Get<BoardRow>(ViewNames.Boards, boardId.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        if (board.Value is null)
        {
            return SindriErrors.BoardNotFound.With($"No board {boardId.Value} (sindri board list shows them)");
        }

        var sessionName = RexWallRatios.SessionNameFor(board.Value.Id.Value);
        if (sessionName is null)
        {
            return SindriErrors.InvalidInput.With($"'{boardId.Value}' is not a valid Rex wall session name");
        }

        var cwd = await RepoCwd(board.Value.Repo, cancellationToken).ConfigureAwait(false);
        var panes = await PanesFor(board.Value, cancellationToken).ConfigureAwait(false);
        if (panes.IsError)
        {
            return panes.Error;
        }

        var tmux = panes.Value.Where(static p => p.IsTmuxBacked).ToList();
        var external = panes.Value.Where(static p => p.IsExternalRex).ToList();
        return new RexWallSyncPlan(sessionName, cwd, rebuild, tmux, external);
    }

    private async ValueTask<Result<List<RexWallPane>>> PanesFor(BoardRow board, CancellationToken cancellationToken)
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

        var boardCards = cards.Value.Where(c => c.Board == board.Id && !c.Archived).Select(static c => c.Id).ToHashSet();
        var linked = links.Value.Where(l => l.Card is { } cid && boardCards.Contains(cid)).Select(static l => l.Session.Value).ToHashSet(StringComparer.Ordinal);
        var rexBySession = ReadRexBlocks(fleet, current, cancellationToken);
        var sessions = current.Sessions
            .Where(s => MatchesBoard(s, board, linked))
            .OrderBy(static s => s.Ref.ToString(), StringComparer.Ordinal)
            .Select(s => ToPane(s, rexBySession))
            .ToList();
        return sessions;
    }

    private static bool MatchesBoard(ObservedSession session, BoardRow board, HashSet<string> linkedSessions) =>
        linkedSessions.Contains(session.Ref.Id.Value)
        || board.Repo is null
        || MatchesRepo(session.Repo?.Value, board.Repo);

    internal static bool MatchesRepo(string? repoName, string boardRepo) =>
        !string.IsNullOrWhiteSpace(repoName)
        && (string.Equals(repoName, boardRepo, StringComparison.OrdinalIgnoreCase)
            || boardRepo.EndsWith("/" + repoName, StringComparison.OrdinalIgnoreCase));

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

    private async ValueTask<string> RepoCwd(string? repoName, CancellationToken cancellationToken)
    {
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        var repos = approved.IsSuccess && approved.Value is { } loaded ? loaded.Profile.Repos ?? [] : [];
        if (repoName is not null && repos.FirstOrDefault(r => MatchesRepo(r.Name, repoName)) is { Path: { Length: > 0 } path })
        {
            return path;
        }

        return snapshot.Current?.Sessions.Select(static s => s.Cwd).FirstOrDefault(static c => !string.IsNullOrWhiteSpace(c)) ?? "/";
    }
}
