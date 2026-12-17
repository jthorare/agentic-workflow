using Aw.Sindri.Ui.Api.Linear;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>
/// One issue of the since-you-looked card, one line at desktop widths (#5228): its key, its title, what changed on it (the state chip and a note), when, and the chips.
/// The state chip comes from the state change itself; priority, project and assignee come from the issue list once it holds the issue, so a row never prints a blank chip.
/// </summary>
internal sealed class LinearSinceRowViewModel : ObservableObject
{
    private static readonly string[] _issueBound = [nameof(StateChip), nameof(HasStateChip), nameof(PriorityChip), nameof(HasPriorityChip), nameof(Project), nameof(HasProject), nameof(Initials), nameof(HasInitials), nameof(IsUrgent)];

    private readonly string _said;
    private readonly string? _movedChip;   // from the state change; null without one

    /// <summary>Builds the row of one issue.</summary>
    /// <param name="changes">Every change on the issue; at least one.</param>
    /// <param name="now">The instant "ago" counts from.</param>
    internal LinearSinceRowViewModel(IReadOnlyList<LinearSinceItem> changes, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var newestFirst = changes.OrderByDescending(static c => c.At).ToList();
        var latest = newestFirst[0];
        Key = latest.Key;
        At = latest.At;
        Title = string.IsNullOrWhiteSpace(latest.Title) ? latest.Key : latest.Title;
        Group = changes.Any(static c => string.Equals(c.Kind, "assigned", StringComparison.Ordinal)) ? LinearSinceGroup.Assigned
            : changes.Any(static c => string.Equals(c.Kind, "state", StringComparison.Ordinal)) ? LinearSinceGroup.Moved
            : LinearSinceGroup.Other;
        _said = string.Join(", ", newestFirst.Select(Labels.LinearSinceChange));
        // Two or more moves read as one span, first From to last To ("Todo → In Review"), so no move is lost. A move away and back
        // ("Todo → In Progress → Todo") would span "Todo → Todo": the chip is then the state alone and the second line says how often it moved.
        var moves = newestFirst.Where(static c => string.Equals(c.Kind, "state", StringComparison.Ordinal)).ToList();
        var roundTrip = moves.Count > 1 && moves[0].To is { Length: > 0 } now0 && string.Equals(moves[^1].From, now0, StringComparison.Ordinal);
        var notShown = newestFirst.Where(c => !IsShownElsewhere(c)).Select(Labels.LinearSinceChange);
        List<string> notes = [.. roundTrip ? notShown.Prepend(Labels.LinearMovedTimes(moves.Count)) : notShown];
        Detail = Labels.LinearSinceDetail(Key, notes);
        Note = string.Join(" · ", notes);
        TimeText = Labels.AgoWords(now - At);
        Name = NameOf(TimeText);
        _movedChip = moves.Count == 0 ? null : roundTrip ? moves[0].To : Labels.LinearStateChip(moves[^1].From, moves[0].To);
        Apply(issue: null);
    }

    /// <summary>The issue key.</summary>
    public string Key { get; }

    /// <summary>The group the row sits in.</summary>
    public LinearSinceGroup Group { get; }

    /// <summary>The newest change's instant.</summary>
    public DateTimeOffset At { get; }

    /// <summary>The issue's title: the row's main line.</summary>
    public string Title { get; }

    /// <summary>The key, then only the changes the chips and the group don't show (a mention), newest first. The row shows it as two columns (<see cref="Key"/>, <see cref="Note"/>); a re-read compares it to keep the row.</summary>
    public string Detail { get; }

    /// <summary>The changes the chips and the group don't show ("Sam Lee mentioned you", "moved twice"), newest first; empty when there is none.</summary>
    public string Note { get; }

    /// <summary>True when there is a note.</summary>
    public bool HasNote => Note.Length > 0;

    /// <summary>The optional columns the row keeps room for: its group's answer, the same for every row of the group, so their columns line up.</summary>
    public LinearSinceColumns Columns { get; internal set => Set(ref field, value); } = LinearSinceColumns.All;

    /// <summary>"2h ago".</summary>
    public string TimeText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The row's accessible name.</summary>
    public string Name { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"Todo → In Progress" (several moves: the first From to the last To; "Todo" for a move away and back), or the issue's state from the list when the row has no state change; empty when neither is known.</summary>
    public string StateChip { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"Urgent"; empty until the list holds the issue, and for no priority.</summary>
    public string PriorityChip { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The project's name; empty until the list holds the issue, and when it has none.</summary>
    public string Project { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The assignee's initials; empty until the list holds the issue, and when it is unassigned.</summary>
    public string Initials { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the issue's priority is Urgent: the chip takes the attention colour.</summary>
    public bool IsUrgent { get; private set => Set(ref field, value); }

    /// <summary>True when there is a state chip.</summary>
    public bool HasStateChip => StateChip.Length > 0;

    /// <summary>True when there is a priority chip.</summary>
    public bool HasPriorityChip => PriorityChip.Length > 0;

    /// <summary>True when there is a project chip.</summary>
    public bool HasProject => Project.Length > 0;

    /// <summary>True when the avatar shows: the assignee is known, and the row is not in "Assigned to you" (there it is always the viewer).</summary>
    public bool HasInitials => Initials.Length > 0 && Group != LinearSinceGroup.Assigned;

    /// <summary>Recomputes the "ago" words and the accessible name as of a later instant: a kept row doesn't say "2h ago" forever.</summary>
    /// <param name="now">The instant "ago" counts from.</param>
    internal void Tick(DateTimeOffset now)
    {
        TimeText = Labels.AgoWords(now - At);
        Name = NameOf(TimeText);
    }

    /// <summary>Takes what the issue list knows of this issue (or nothing, when it isn't listed).</summary>
    /// <param name="issue">The listed issue.</param>
    internal void Apply(LinearIssueRow? issue)
    {
        StateChip = _movedChip ?? issue?.State.Name ?? string.Empty;
        PriorityChip = PriorityOf(issue);
        Project = issue?.Project?.Name ?? string.Empty;
        Initials = InitialsOf(issue);
        IsUrgent = issue is { Priority: 1 };
        foreach (var name in _issueBound)
        {
            OnChanged(name);
        }
    }

    private string NameOf(string ago) => Key + ", " + Title + ", " + _said + ", " + ago;

    // A state move is the state chip; an assignment is the group's heading.
    private static bool IsShownElsewhere(LinearSinceItem change) => string.Equals(change.Kind, "state", StringComparison.Ordinal) || string.Equals(change.Kind, "assigned", StringComparison.Ordinal);

    private static string PriorityOf(LinearIssueRow? issue) => issue is { Priority: > 0 } ? Labels.LinearPriority(issue.Priority) : string.Empty;

    private static string InitialsOf(LinearIssueRow? issue) => issue?.Assignee is { } who ? Labels.LinearInitials(who.Name) : string.Empty;
}
