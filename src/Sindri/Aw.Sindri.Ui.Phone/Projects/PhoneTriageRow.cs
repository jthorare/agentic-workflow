using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>One Linear issue that waits for a decision. It stays the same object while it waits, so a retry sends the same id.</summary>
internal sealed class PhoneTriageRow : ObservableObject
{
    private readonly Dictionary<string, string> _sent = new(StringComparer.Ordinal);
    private LinearIssueRow _issue;

    /// <summary>An issue.</summary>
    /// <param name="issue">The issue as served.</param>
    /// <param name="act">Sends one action for it.</param>
    internal PhoneTriageRow(LinearIssueRow issue, Func<PhoneTriageRow, string, Task> act)
    {
        _issue = issue;
        SendToBoard = new PhoneCommand(() => act(this, "send_to_board"));
        Accept = new PhoneCommand(() => act(this, "accept"));
        Snooze = new PhoneCommand(() => act(this, "snooze"));
        AskDecline = new PhoneCommand(() => (Problem, IsAskingDecline) = (null, true));
        Keep = new PhoneCommand(() => IsAskingDecline = false);
        Decline = new PhoneCommand(() => act(this, "decline"));
    }

    public string Key => _issue.Key;

    public string Title => UntrustedText.Line(_issue.Title);

    public IReadOnlyList<PhoneChip> Chips { get; private set => Set(ref field, value); } = [];

    public string Summary { get; private set => Set(ref field, value); } = string.Empty;

    public bool IsBusy
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(IsReady));
        }
    }

    public bool IsReady => !IsBusy;

    public bool IsAskingDecline { get; internal set => Set(ref field, value); }

    /// <summary>Gets why the last action didn't count, or null.</summary>
    public string? Problem { get; internal set => Set(ref field, value); }

    public string DeclineQuestion => $"Decline {Key}? It leaves triage in Linear too.";

    public string SendToBoardName => $"Send {Key} to the Triage board";

    public string AcceptName => $"Accept {Key}";

    public string SnoozeName => $"Snooze {Key}";

    public string DeclineName => $"Decline {Key}";

    public string KeepName => $"Keep {Key} in triage";

    public PhoneCommand SendToBoard { get; }

    public PhoneCommand Accept { get; }

    public PhoneCommand Snooze { get; }

    public PhoneCommand AskDecline { get; }

    public PhoneCommand Keep { get; }

    public PhoneCommand Decline { get; }

    internal void Show(LinearIssueRow issue, DateTimeOffset now)
    {
        _issue = issue;
        List<PhoneChip> chips = [new(issue.Key, PhoneTone.Neutral)];
        if (issue.Priority is >= 1 and <= 4)
        {
            var tone = issue.Priority switch { 1 => PhoneTone.Error, 2 => PhoneTone.Warning, _ => PhoneTone.Neutral };
            chips.Add(new(Labels.LinearPriority(issue.Priority), tone));
        }

        chips.AddRange(issue.Labels.Select(static l => new PhoneChip(UntrustedText.Line(l.Name), PhoneTone.Neutral)));
        Chips = chips.SequenceEqual(Chips) ? Chips : chips;
        var who = issue.Assignee is { } person ? UntrustedText.Line(person.Name) : Labels.LinearUnassigned;
        Summary = string.Join(" · ", issue.Team.Key, who, "updated " + Labels.ProjectActive(now - issue.UpdatedAt));
        OnChanged(nameof(Title));
    }

    /// <summary>The id one action goes out with. A second try of the same action has the same one, so Sindri does it once.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The id.</returns>
    internal string ClientId(string action)
    {
        if (!_sent.TryGetValue(action, out var id))
        {
            _sent[action] = id = Guid.NewGuid().ToString("D");
        }

        return id;
    }

    internal bool Matches(string search) =>
        Key.Contains(search, StringComparison.OrdinalIgnoreCase)
        || _issue.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
        || (_issue.Assignee?.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
        || _issue.Labels.Any(l => l.Name.Contains(search, StringComparison.OrdinalIgnoreCase));
}
