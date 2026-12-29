using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>Which live sessions the boards link to the work a text names (issue 6113). It only warns, so a link it misses costs nothing but the warning.</summary>
internal static class SimilarSessions
{
    /// <summary>The live sessions on any of <paramref name="refs"/>, each once.</summary>
    /// <param name="refs">What the text names.</param>
    /// <param name="repo">The chosen profile repo, which a bare number belongs to.</param>
    /// <param name="boards">The boards with their cards.</param>
    /// <param name="live">The live sessions.</param>
    /// <returns>The rows.</returns>
    internal static IReadOnlyList<SimilarSessionRow> Find(IReadOnlyList<TicketRef> refs, string repo, IReadOnlyList<ComposedBoardView> boards, IReadOnlyList<SessionRowView> live)
    {
        if (refs.Count == 0 || live.Count == 0)
        {
            return [];
        }

        var linked = boards.SelectMany(Links).ToList();
        var own = OwnRepo(repo, boards, linked, live);
        return [.. refs
            .SelectMany(wanted => linked.Where(l => On(l, wanted, own)).SelectMany(l => l.Sessions).Select(id => (wanted, Session: live.FirstOrDefault(s => Is(s, id)))))
            .Where(found => found.Session is not null)
            .DistinctBy(found => found.Session!.Ref, StringComparer.Ordinal)
            .Select(found => Row(found.wanted, found.Session!))];
    }

    /// <summary>The live sessions the form itself started on any of <paramref name="refs"/>.</summary>
    /// <param name="refs">What the text names.</param>
    /// <param name="repo">The chosen profile repo.</param>
    /// <param name="started">What the form started in this run.</param>
    /// <param name="live">The live sessions.</param>
    /// <returns>The rows.</returns>
    internal static IEnumerable<SimilarSessionRow> FromHere(IReadOnlyList<TicketRef> refs, string repo, IReadOnlyList<StartedWork> started, IReadOnlyList<SessionRowView> live) =>
        refs.SelectMany(wanted => started.Where(w => w.Refs.Any(r => Same(wanted, repo, r, w.Repo)))
            .SelectMany(w => live.Where(s => string.Equals(s.Host.Session, w.Tmux, StringComparison.Ordinal)))
            .Select(session => Row(wanted, session)));

    // a bare number belongs to the profile repo it was typed for, so it is compared with an 'owner/name' by the name
    private static bool Same(TicketRef wanted, string wantedRepo, TicketRef started, string startedRepo)
    {
        if (wanted.Key is not null || started.Key is not null)
        {
            return string.Equals(wanted.Key, started.Key, StringComparison.OrdinalIgnoreCase);
        }

        var (a, b) = (wanted.Repo ?? wantedRepo, started.Repo ?? startedRepo);
        if (!a.Contains('/', StringComparison.Ordinal) || !b.Contains('/', StringComparison.Ordinal))
        {
            (a, b) = (a[(a.LastIndexOf('/') + 1)..], b[(b.LastIndexOf('/') + 1)..]);
        }

        return wanted.Number == started.Number && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    // The 'owner/name' the chosen profile repo is, which a bare number belongs to; null when it can't be told. As BoardSessionScope.MatchesRepo
    // does, the name counts; the app has no list of clones, so a repo's own board that lists the chosen repo's sessions stands in for it.
    private static string? OwnRepo(string repo, IReadOnlyList<ComposedBoardView> boards, List<WorkLink> linked, IReadOnlyList<SessionRowView> live)
    {
        var named = linked.SelectMany(l => new[] { l.Repo, Numbered(l.IssueKey, l.Repo)?.Repo, Numbered(l.Pr, boardRepo: null)?.Repo })
            .OfType<string>()
            .Where(full => string.Equals(full, repo, StringComparison.OrdinalIgnoreCase) || full.EndsWith("/" + repo, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var ran = boards.Where(b => b.Board.ProjectKey is null && b.Board.Id.StartsWith("repo:", StringComparison.Ordinal)
                && Links(b).SelectMany(l => l.Sessions).Any(id => live.Any(s => Is(s, id) && string.Equals(s.Repo, repo, StringComparison.OrdinalIgnoreCase))))
            .Select(b => b.Board.Repo)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var both = ran.Intersect(named, StringComparer.OrdinalIgnoreCase).ToList();
        var left = both.Count > 0 ? both : named.Count > 0 ? named : ran;
        return left.Count == 1 ? left[0] : null;
    }

    private static IEnumerable<WorkLink> Links(ComposedBoardView board)
    {
        var repo = board.Board.Repo;
        var cards = (board.Cards ?? []).Select(c => new WorkLink(repo, c.Card.IssueKey, c.Card.PrimaryPr ?? c.Pr?.Pr, c.Sessions ?? []));
        var pulls = (board.PrOnly ?? []).Select(p => new WorkLink(repo, IssueKey: null, p.Pr.Pr, p.Sessions ?? []));
        var sessions = (board.SessionOnly ?? []).Select(s => new WorkLink(repo, s.IssueKey, Pr: null, s.Sessions ?? []));
        return cards.Concat(pulls).Concat(sessions);
    }

    private static bool On(WorkLink link, TicketRef wanted, string? own)
    {
        if (wanted.Key is { } key)
        {
            return string.Equals(link.IssueKey, key, StringComparison.OrdinalIgnoreCase);
        }

        var repo = wanted.Repo ?? own;
        return repo is not null && (Is(Numbered(link.IssueKey, link.Repo), repo, wanted.Number) || Is(Numbered(link.Pr, boardRepo: null), repo, wanted.Number));
    }

    private static bool Is((string Repo, int Number)? work, string repo, int number) =>
        work is { } found && found.Number == number && string.Equals(found.Repo, repo, StringComparison.OrdinalIgnoreCase);

    // 'GH-12' and '#12' are the board's repo's, 'owner/name#12' names its own; a tracker key is none of these
    private static (string Repo, int Number)? Numbered(string? text, string? boardRepo)
    {
        if (text is null)
        {
            return null;
        }

        var bare = text.StartsWith("GH-", StringComparison.OrdinalIgnoreCase);
        var hash = text.LastIndexOf('#');
        var repo = !bare && hash > 0 ? text[..hash] : boardRepo;
        var digits = bare ? text[3..] : hash >= 0 ? text[(hash + 1)..] : string.Empty;
        return repo is not null && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? (repo, number) : null;
    }

    // the boards name a session by its id, or by the name of the Sindri launch that started it
    private static bool Is(SessionRowView session, string id) =>
        string.Equals(session.Id, id, StringComparison.Ordinal) || string.Equals(session.Ref, id, StringComparison.Ordinal)
        || (session.LaunchId is { } launch && string.Equals("snd-" + launch, id, StringComparison.Ordinal));

    private static SimilarSessionRow Row(TicketRef wanted, SessionRowView session) =>
        new(session.Ref, Labels.NewAgentSimilarDetail(wanted.Text, session.ProviderLabel, session.State), SessionPresentation.Title(session));

    private sealed record WorkLink(string? Repo, string? IssueKey, string? Pr, IReadOnlyList<string> Sessions);
}
