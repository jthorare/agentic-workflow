using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Collects the live tmux-backed panes and external non-tmux Rex panes for a board's Wall sync (boards spec PR 12).</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardWallCollector(IBoardViewReader views, ISessionSnapshot snapshot, IFleetStates fleet,
    IApprovedProfile approvals, IRepoOrigins? origins = null, ICardLaunchNames? started = null)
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

        var repos = await BoardRepoClones.Repos(approvals, cancellationToken).ConfigureAwait(false);
        var clones = BoardRepoClones.Of(board.Value.Repo, repos, origins);
        var cwd = RepoCwd(board.Value.Repo, clones, BoardRepoClones.Paths(repos));
        var panes = await PanesFor(board.Value, clones, cancellationToken).ConfigureAwait(false);
        if (panes.IsError)
        {
            return panes.Error;
        }

        var tmux = panes.Value.Where(static p => p.IsTmuxBacked).ToList();
        var external = panes.Value.Where(static p => p.IsExternalRex).ToList();
        return new RexWallSyncPlan(sessionName, cwd, rebuild, tmux, external);
    }

    private async ValueTask<Result<List<RexWallPane>>> PanesFor(BoardRow board, IReadOnlySet<string>? clones, CancellationToken cancellationToken)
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

        var linked = await Linked(board, cards.Value, links.Value, cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        var rexBySession = ReadRexBlocks(fleet, current, cancellationToken);
        var sessions = current.Sessions
            .Where(s => BoardSessionScope.Matches(s, board, linked.Value, clones))
            .OrderBy(static s => s.Ref.ToString(), StringComparer.Ordinal)
            .Select(s => ToPane(s, rexBySession))
            .ToList();
        return sessions;
    }

    // the sessions of the board's open cards, with the agents those cards started, as Work -> Wall lists them
    private async ValueTask<Result<IReadOnlySet<string>>> Linked(BoardRow board, IReadOnlyList<BoardCardRow> cards, IReadOnlyList<SessionLinkRow> links, CancellationToken cancellationToken)
    {
        var bound = BoardSessionScope.LinkedSessions(board, cards, links);
        if (started is null)
        {
            return Results.Success(bound);
        }

        var launched = await started.Of([.. cards.Where(c => c.Board == board.Id && !c.Archived)], cancellationToken).ConfigureAwait(false);
        return launched.IsError ? launched.Error : Results.Success<IReadOnlySet<string>>(bound.Union(launched.Value, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal));
    }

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

    private string RepoCwd(string? repoName, IReadOnlySet<string>? clones, IReadOnlyDictionary<string, string> repos)
    {
        if (repoName is not null)
        {
            // why: the checkout named like the board's repo first, else the first clone by name
            var name = repos.Keys.OrderBy(r => BoardSessionScope.MatchesRepo(r, repoName) ? 0 : 1)
                .ThenBy(static r => r, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(r => BoardSessionScope.MatchesRepo(r, repoName, clones));
            if (name is not null && repos[name] is { Length: > 0 } path)
            {
                return path;
            }
        }

        return snapshot.Current?.Sessions.Select(static s => s.Cwd).FirstOrDefault(static c => !string.IsNullOrWhiteSpace(c)) ?? "/";
    }
}
