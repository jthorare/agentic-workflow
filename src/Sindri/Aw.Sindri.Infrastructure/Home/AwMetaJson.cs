using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Infrastructure.Home;

/// <summary>
/// Reads aw-meta's '--json' answers into a <see cref="MetaTeamRead"/> (home spec §3.3, fields checked on 2026-11-12): camelCase keys, enum values as PascalCase strings.
/// A missing optional key is null; a missing list is empty; a value of the wrong type throws, and the reader makes the read unavailable.
/// </summary>
internal static class AwMetaJson
{
    /// <summary>The read from the four answers.</summary>
    /// <param name="lanesContext">'lanes-context --json': {recycleAt, lanes[], attention}.</param>
    /// <param name="status">'status --json': {mergeQueue[], lanes: {entries[]}}.</param>
    /// <param name="usage">'usage --json': {subjects[], attention}.</param>
    /// <param name="teamList">'team-list --json': {teams[]}, or null when it was not read.</param>
    /// <returns>The read.</returns>
    public static MetaTeamRead Parse(string lanesContext, string status, string usage, string? teamList)
    {
        using var context = JsonDocument.Parse(lanesContext);
        using var state = JsonDocument.Parse(status);
        using var subjects = JsonDocument.Parse(usage);
        var (repo, team) = SelectedTeam(teamList);
        var sessionNames = SessionNames(state.RootElement);
        var lanes = Items(context.RootElement, "lanes").Select(l => Lane(l, sessionNames, team)).ToList();
        var queue = Items(state.RootElement, "mergeQueue").Select(Queued).ToList();
        var usages = Items(subjects.RootElement, "subjects").Select(Usage).ToList();
        return new MetaTeamRead(Number(context.RootElement, "recycleAt") ?? 0, lanes, queue, usages, repo, Unavailable: null);
    }

    /// <summary>Whether 'team-list --json' says that this box has no aw-meta team: a 'teams' list with nothing in it. Anything else, JSON this build can't read included, is not that.</summary>
    /// <param name="teamList">The answer.</param>
    /// <returns>True for an empty list.</returns>
    public static bool HasNoTeam(string teamList)
    {
        try
        {
            using var document = JsonDocument.Parse(teamList);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("teams", out var teams) && teams.ValueKind == JsonValueKind.Array && teams.GetArrayLength() == 0;
        }
        catch (JsonException)   // boundary: aw-meta's JSON is outside text
        {
            return false;
        }
    }

    /// <summary>The name of the team 'team-list --json' marks as selected, which is the team every command without '--team' acts on.</summary>
    /// <param name="teamList">The answer.</param>
    /// <returns>The name; null when no team is marked, its name is not a valid one, or this build can't read the JSON.</returns>
    public static string? SelectedName(string teamList)
    {
        try
        {
            using var document = JsonDocument.Parse(teamList);
            var name = Items(document.RootElement, "teams")
                .Where(static t => t.TryGetProperty("selected", out var selected) && selected.ValueKind == JsonValueKind.True)
                .Select(static t => Text(t, "name"))
                .FirstOrDefault();
            return MetaQueryRules.TeamProblem(name) is null ? name : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)   // boundary: aw-meta's JSON is outside text
        {
            return null;
        }
    }

    /// <summary>The live teams from 'team-list --json': {teams[]} with name and live. Returns null when 'teams' is empty (no team on this box); throws on any other shape.</summary>
    /// <param name="teamList">The answer.</param>
    /// <returns>The names of the live teams in the order listed, or null when no team exists at all.</returns>
    public static IReadOnlyList<string>? LiveTeams(string teamList)
    {
        using var document = JsonDocument.Parse(teamList);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("teams", out var teams)
            || teams.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("team-list has no teams array");
        }

        if (teams.GetArrayLength() == 0)
        {
            return null;
        }

        var live = new List<string>();
        foreach (var entry in teams.EnumerateArray())
        {
            if (LiveName(entry) is { } name)
            {
                live.Add(name);
            }
        }

        return live;
    }

    private static string? LiveName(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("team-list entry is not an object");
        }

        return entry.TryGetProperty("live", out var isLive) && isLive.ValueKind == JsonValueKind.True
            ? Text(entry, "name") ?? throw new JsonException("live team has no name")
            : null;
    }

    /// <summary>The questions from 'owner --json --all': {questions[]} with number, askedBy, text, askedAt, answer and answeredAt.</summary>
    /// <param name="owner">The answer.</param>
    /// <returns>The questions, in the order aw-meta printed them.</returns>
    public static IReadOnlyList<MetaOwnerQuestion> OwnerQuestions(string owner)
    {
        using var document = JsonDocument.Parse(owner);
        return [.. Items(document.RootElement, "questions").Select(static q => new MetaOwnerQuestion(
            q.GetProperty("number").GetInt32(), Text(q, "askedBy") ?? "", Text(q, "text") ?? "", Time(q, "askedAt") ?? DateTimeOffset.MinValue, Text(q, "answer"), Time(q, "answeredAt")))];
    }

    /// <summary>One pull request's gate from 'status --json' mergeQueue[]: who sent ready, the gate verdict and whether GitHub's queue holds it. Not queued reads as no gate.</summary>
    /// <param name="status">The answer.</param>
    /// <param name="pr">The pull request number.</param>
    /// <param name="team">The team asked for.</param>
    /// <returns>The gate, read through the program.</returns>
    public static MetaPrGate PrGate(string status, int pr, string? team)
    {
        using var document = JsonDocument.Parse(status);
        var queued = Items(document.RootElement, "mergeQueue").Select(Queued).FirstOrDefault(q => q.Pr == pr);
        var empty = MetaPrGate.Empty(pr, team, MetaReadOutcome.Cli, problem: null);
        return queued is null ? empty : empty with { ReadyFrom = queued.From, Gate = queued.Gate, HandedToGithub = queued.Github is not null };
    }

    // 'status' lanes.entries[]: lane -> its tmux session name. The real box prints no entries (capture of 2026-11-21), so Lane falls back to '<team>-<lane>'.
    private static Dictionary<string, string> SessionNames(JsonElement status)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in Items(status, "lanes", "entries"))
        {
            if (Text(entry, "lane") is { } lane && Text(entry, "sessionName") is { } name)
            {
                _ = names.TryAdd(lane, name);
            }
        }

        return names;
    }

    // why: aw-meta names a lane's tmux session '<team>-<lane>' (TeamConfig: session names are "team-lane"), which is what a merge-queue entry's 'from' holds
    private static MetaLane Lane(JsonElement lane, Dictionary<string, string> sessionNames, string? team)
    {
        var name = Text(lane, "lane") ?? "";
        var session = sessionNames.TryGetValue(name, out var listed) ? listed : team is null ? null : $"{team}-{name}";
        return new MetaLane(name, session, Text(lane, "session"), Number(lane, "tokens"), Number(lane, "threshold") ?? 0, Text(lane, "verdict") ?? "Unknown");
    }

    private static MetaQueuedPr Queued(JsonElement queued) =>
        new(queued.GetProperty("pr").GetInt32(), Text(queued, "from") ?? "", Text(queued, "gate") ?? "none", Text(queued, "github"));

    private static MetaUsage Usage(JsonElement subject) =>
        new(Text(subject, "subject") ?? "", Text(subject, "state") ?? "Unknown", Text(subject, "kind"), Time(subject, "resetsAt"), Text(subject, "agent"));

    // The selected team's repository directory and name; the only team when one is listed and none is marked selected.
    private static (string? Repo, string? Team) SelectedTeam(string? teamList)
    {
        if (teamList is null)
        {
            return (null, null);
        }

        using var teams = JsonDocument.Parse(teamList);
        var all = Items(teams.RootElement, "teams").ToList();
        var chosen = all.Where(static t => t.TryGetProperty("selected", out var s) && s.ValueKind == JsonValueKind.True).ToList();
        JsonElement? team = chosen.Count == 1 ? chosen[0] : all.Count == 1 ? all[0] : null;
        return team is { } t ? (Text(t, "repo"), Text(t, "name")) : (null, null);
    }

    private static IEnumerable<JsonElement> Items(JsonElement root, params string[] path)
    {
        var at = root;
        foreach (var key in path)
        {
            if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(key, out at))
            {
                return [];
            }
        }

        return at.ValueKind == JsonValueKind.Array ? [.. at.EnumerateArray()] : [];
    }

    private static string? Text(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long? Number(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt64() : null;

    private static DateTimeOffset? Time(JsonElement element, string key) =>
        Text(element, key) is { } text ? DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) : null;
}
