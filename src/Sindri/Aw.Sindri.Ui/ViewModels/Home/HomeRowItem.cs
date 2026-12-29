using System.ComponentModel;
using System.Text.RegularExpressions;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.ViewModels.Rows;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>A Home row as the row list draws it (home spec §7.1 "Row"): a plain map of the API's row. A read keeps the object of a row that is still there (<see cref="Take"/>).</summary>
internal sealed class HomeRowItem : IRowItem
{
    /// <summary>The fact column keys, in the order the row shows them.</summary>
    internal const string Why = "why";

    /// <inheritdoc cref="Why" />
    internal const string Object = "object";

    /// <inheritdoc cref="Why" />
    internal const string From = "from";

    private const string ShowAllKey = "home.moving.show-all";

    private HomeRowItem(HomeRowView row)
    {
        Row = row;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The API's row.</summary>
    internal HomeRowView Row { get; private set; }

    /// <inheritdoc />
    public string Key => Row.Id;

    /// <inheritdoc />
    public string Id { get; private set; } = string.Empty;

    /// <inheritdoc />
    public string Title => Row.Title;

    /// <inheritdoc />
    public string? SubLine { get; private set; }

    /// <inheritdoc />
    public string Kind { get; private set; } = string.Empty;

    /// <inheritdoc />
    public RowStateClass StateClass { get; private set; }

    /// <inheritdoc />
    public string? StateKey { get; private set; }

    /// <inheritdoc />
    public bool Unread { get; private set; }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, RowFact> Facts { get; private set; } = new Dictionary<string, RowFact>(StringComparer.Ordinal);

    /// <inheritdoc />
    public string Age { get; private set; } = string.Empty;

    /// <inheritdoc />
    public RowWaitsOn? WaitsOn { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<RowAction> Actions => [];

    /// <summary>True for a row of the minion queue: routine agent coordination that waits on no one but agents.</summary>
    internal bool IsMinion => string.Equals(Row.Channel, "minion", StringComparison.Ordinal);

    /// <summary>The urgencies, most urgent first.</summary>
    internal static IReadOnlyList<string> Urgencies { get; } = ["blocking", "waiting", "later"];

    /// <summary>How much waits on the row, as Sindri serves it. An older Sindri sends none: then a decision's own urgency, else 'blocking' when something waits behind the row and 'waiting' when nothing does.</summary>
    internal string Urgency => Row.Urgency ?? Row.Decision?.Urgency ?? (Row.Rank.Blocks > 0 ? Urgencies[0] : Urgencies[1]);

    /// <summary>Maps an API row.</summary>
    /// <param name="row">The row as served.</param>
    /// <param name="now">The time the age counts to.</param>
    /// <param name="zone">The zone a reset time is said in; this computer's when not given.</param>
    /// <returns>The row to draw.</returns>
    internal static HomeRowItem Of(HomeRowView row, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        var needsYou = string.Equals(row.Group, "needs-you", StringComparison.Ordinal);
        var subject = Fact(row, Object);
        var id = subject is not null && DisplayId.IsMatch(subject) ? subject : string.Empty;
        var facts = new Dictionary<string, RowFact>(StringComparer.Ordinal);
        Put(facts, Why, RowFactKind.Text, WhyText(row));
        Put(facts, Object, RowFactKind.Ref, ObjectText(row, subject, id.Length > 0));
        Put(facts, From, RowFactKind.Person, Fact(row, From));
        return new HomeRowItem(row)
        {
            Id = id,
            SubLine = NextStep(row.Decision) ?? ResetLine(row.ResetsAt, now, zone ?? TimeZoneInfo.Local),
            Kind = HomeSplits.GrammarKind(row.Kind),
            StateClass = StateOf(row, needsYou),
            StateKey = string.Equals(row.Kind, "mention", StringComparison.Ordinal) ? "mention" : null,
            Unread = string.Equals(row.State, "open", StringComparison.Ordinal),
            Facts = facts,
            Age = Labels.Age(now - row.Since),
            WaitsOn = needsYou ? null : Waits(row.WaitsOn),   // why: the Needs you header already says who (spec §7.1); only Moving's rows vary
        };
    }

    /// <summary>True on the line that opens Agents, which is no row of the API.</summary>
    internal bool IsShowAll => string.Equals(Key, ShowAllKey, StringComparison.Ordinal);

    /// <summary>The line after Moving's last shown one.</summary>
    /// <param name="title">Its words.</param>
    /// <returns>The line.</returns>
    internal static HomeRowItem ShowAll(string title) =>
        new(new HomeRowView(ShowAllKey, 0, string.Empty, "moving", title, [], string.Empty, default, new HomeRankView(0, 0, 0, 0), [], [], "open", SnoozeUntil: null, DoneAt: null, [], new HomeSourceView("app", default, Connection: null))) { Kind = "item" };

    /// <summary>Takes the values of a newer read of the same row. It says it changed only when something the row draws or a screen reader hears differs, so an unchanged row is not read again.</summary>
    /// <param name="fresh">The newer row, with the same key.</param>
    internal void Take(HomeRowItem fresh)
    {
        ArgumentNullException.ThrowIfNull(fresh);
        var changed = !LooksLike(fresh);
        (Row, Id, SubLine, Kind, StateClass) = (fresh.Row, fresh.Id, fresh.SubLine, fresh.Kind, fresh.StateClass);
        (StateKey, Unread, Facts, Age, WaitsOn) = (fresh.StateKey, fresh.Unread, fresh.Facts, fresh.Age, fresh.WaitsOn);
        if (changed)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    private bool LooksLike(HomeRowItem other) =>
        (Id, Title, SubLine, Kind, StateClass) == (other.Id, other.Title, other.SubLine, other.Kind, other.StateClass)
        && (StateKey, Unread, Age, WaitsOn) == (other.StateKey, other.Unread, other.Age, other.WaitsOn)
        && Facts.Count == other.Facts.Count && Facts.All(f => other.Facts.TryGetValue(f.Key, out var fact) && fact == f.Value);

    // #3120, ENG-412, r-0412: the ids the row shows in mono before its title.
    private static Regex DisplayId { get; } = new(@"^(#\d+|[A-Z][A-Z0-9]*-\d+|r-\d+)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking, Regex.InfiniteMatchTimeout);

    // "blocks N" (#3733 frames, spec §7.1): the why cell says it only when the row blocks 2 or more; under that it says the kind's reason word.
    private static Regex BlocksCount { get; } = new(@"^blocks (?<n>\d+)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking, Regex.InfiniteMatchTimeout);

    // A decision's sub-line: what the owner does next, then its project when a source knows one.
    private static string? NextStep(HomeDecisionView? decision) =>
        decision is null ? null : string.IsNullOrEmpty(decision.Project) ? decision.NextAction : $"{decision.NextAction} · {decision.Project}";

    private static string? ResetLine(DateTimeOffset? resetsAt, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (resetsAt is not { } at)
        {
            return null;
        }

        var local = TimeZoneInfo.ConvertTime(at, zone);
        var isToday = local.Date == TimeZoneInfo.ConvertTime(now, zone).Date;
        var date = local.ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture);
        var time = local.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        // why: a lane stays listed past its reset while its screen still shows the stop
        return at <= now ? Labels.HomeReset(isToday ? null : date, time) : Labels.HomeResets(isToday ? "today" : date, time);
    }

    private static string? WhyText(HomeRowView row)
    {
        var why = Fact(row, Why);
        if (why is null || !BlocksCount.IsMatch(why))
        {
            return row.Decision is { Surfaces.Count: > 1 } asked ? Labels.HomePlacesAsk(asked.Surfaces.Count) : why;
        }

        var blocks = int.Parse(BlocksCount.Match(why).Groups["n"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
        return blocks >= 2 ? why : Labels.HomeReason(row.Kind) ?? why;
    }

    // The object cell names the kind and the place (spec §7.1 "kind and place only"): a row whose id leads it names its repo, a session row its session, and a
    // decision its repo when it has one (its own object is a run or a question number, which names no place).
    private static string? ObjectText(HomeRowView row, string? subject, bool hasId)
    {
        if (hasId || (row.Decision is not null && !string.IsNullOrEmpty(row.Repo)))
        {
            return string.IsNullOrEmpty(row.Repo) ? null : Labels.HomeObjectRepo(row.Repo);
        }

        // why: a waiting skill is drawn as a session, but its object is the run it works for
        return row.Decision is null && !string.IsNullOrEmpty(subject) && string.Equals(HomeSplits.GrammarKind(row.Kind), "session", StringComparison.Ordinal) ? Labels.HomeObjectSession(subject) : subject;
    }

    private static string? Fact(HomeRowView row, string kind) => row.Facts.FirstOrDefault(f => string.Equals(f.Kind, kind, StringComparison.Ordinal))?.Text;

    private static void Put(Dictionary<string, RowFact> facts, string key, RowFactKind kind, string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            facts[key] = new RowFact(kind, text);
        }
    }

    // The glyph follows the class: a failed run is the x, a ready PR the open ring, a review the ring with a dot, the rest of Needs you the diamond.
    private static RowStateClass StateOf(HomeRowView row, bool needsYou) => row.Kind switch
    {
        "run-failed" => RowStateClass.Failed,
        "pr-ready-merge" => RowStateClass.Open,
        _ => needsYou ? RowStateClass.Waiting : RowStateClass.Active,
    };

    private static RowWaitsOn Waits(string who) => who switch
    {
        "you" => new RowWaitsOn(RowWho.Me, who),
        "reviewer" => new RowWaitsOn(RowWho.Reviewer, who),
        "CI" => new RowWaitsOn(RowWho.Ci, who),
        "agent" => new RowWaitsOn(RowWho.Agent, who),
        _ => new RowWaitsOn(RowWho.Person, who),
    };
}
