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
        return [.. refs
            .SelectMany(wanted => linked.Where(l => On(l, wanted, repo)).SelectMany(l => l.Sessions).Select(id => (wanted, Session: live.FirstOrDefault(s => Is(s, id)))))
            .Where(found => found.Session is not null)
            .DistinctBy(found => found.Session!.Ref, StringComparer.Ordinal)
            .Select(found => Row(found.wanted, found.Session!))];
    }

    private static IEnumerable<WorkLink> Links(ComposedBoardView board)
    {
        var repo = board.Board.Repo;
        var cards = (board.Cards ?? []).Select(c => new WorkLink(repo, c.Card.IssueKey, c.Card.PrimaryPr ?? c.Pr?.Pr, c.Sessions ?? []));
        var pulls = (board.PrOnly ?? []).Select(p => new WorkLink(repo, IssueKey: null, p.Pr.Pr, p.Sessions ?? []));
        var sessions = (board.SessionOnly ?? []).Select(s => new WorkLink(repo, s.IssueKey, Pr: null, s.Sessions ?? []));
        return cards.Concat(pulls).Concat(sessions);
    }

    private static bool On(WorkLink link, TicketRef wanted, string repo)
    {
        if (wanted.Key is { } key)
        {
            return string.Equals(link.IssueKey, key, StringComparison.OrdinalIgnoreCase);
        }

        var number = wanted.Number.ToString(CultureInfo.InvariantCulture);
        var issue = string.Equals(link.IssueKey, "GH-" + number, StringComparison.OrdinalIgnoreCase) && Same(link.Repo, wanted.Repo, repo);
        var hash = link.Pr?.LastIndexOf('#') ?? -1;
        return issue || (hash > 0 && string.Equals(link.Pr![(hash + 1)..], number, StringComparison.Ordinal) && Same(link.Pr[..hash], wanted.Repo, repo));
    }

    // 'owner/name' against the one the text says, else against the chosen repo's name
    private static bool Same(string? full, string? said, string repo) =>
        full is not null && (said is not null
            ? string.Equals(full, said, StringComparison.OrdinalIgnoreCase)
            : string.Equals(full, repo, StringComparison.OrdinalIgnoreCase) || full.EndsWith("/" + repo, StringComparison.OrdinalIgnoreCase));

    // the boards name a session by its id, or by the name of the Sindri launch that started it
    private static bool Is(SessionRowView session, string id) =>
        string.Equals(session.Id, id, StringComparison.Ordinal) || string.Equals(session.Ref, id, StringComparison.Ordinal)
        || (session.LaunchId is { } launch && string.Equals("snd-" + launch, id, StringComparison.Ordinal));

    private static SimilarSessionRow Row(TicketRef wanted, SessionRowView session) =>
        new(session.Ref, Labels.NewAgentSimilarDetail(wanted.Text, session.ProviderLabel, session.State), SessionPresentation.Title(session));

    private sealed record WorkLink(string? Repo, string? IssueKey, string? Pr, IReadOnlyList<string> Sessions);
}
