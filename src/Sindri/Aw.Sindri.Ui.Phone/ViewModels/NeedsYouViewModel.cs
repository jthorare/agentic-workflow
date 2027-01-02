using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Snapshots;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.NeedsYou;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The Needs You tab. What was read stays on the screen while the link is gone, with its buttons off. Only its words are kept for the next start, with no answer
/// to tap, see <see cref="SnapshotCache"/>. An answer is sent once per tap:
/// after a call that failed the tab reads what Sindri holds, and never sends again by itself.
/// </summary>
internal sealed partial class NeedsYouViewModel : ObservableObject, IPhoneTab
{
    private readonly SindriApiClient _api;
    private readonly Func<Uri> _address;
    private readonly IAppLock _owner;
    private readonly TimeProvider _clock;
    private readonly ComputerSnapshots _snapshots;
    private readonly SteadyCards _list;
    private readonly Dictionary<string, TapNote> _why = new(StringComparer.Ordinal);
    private Dictionary<string, NeedsYouCard> _questions = new(StringComparer.Ordinal);
    private bool _answering;
    private int _generation;

    internal NeedsYouViewModel(SindriApiClient api, Func<Uri> address, IAppLock owner, TimeProvider clock, ComputerSnapshots? snapshots = null)
    {
        (_api, _address, _owner, _clock, _snapshots) = (api, address, owner, clock, snapshots ?? ComputerSnapshots.None);
        _list = new SteadyCards(clock);
        Panes = new ListDetail(_list.Shown);
        Reload = new PhoneCommand(Load);
        ShowKept();
    }

    /// <summary>Gets what waits.</summary>
    public IReadOnlyList<NeedsYouCard> Cards => _list.Shown;

    /// <summary>Gets what waits as a list with the picked one beside it.</summary>
    public ListDetail Panes { get; }

    /// <inheritdoc />
    public string? Badge => _list.Waiting > 0 ? _list.Waiting.ToString(CultureInfo.InvariantCulture) : null;

    /// <inheritdoc />
    long? IPhoneTab.Head => Head;

    /// <inheritdoc />
    public bool Follows(string type) => EventReach.NeedsYou(type);

    /// <inheritdoc />
    public TimeSpan GoodFor => ReadPace.GoodFor;

    /// <summary>Gets a value indicating whether nothing was read yet and a read is under way.</summary>
    public bool IsLoading
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsEmpty));
        }
    }

    /// <summary>Gets a value indicating whether Sindri was read and nothing waits.</summary>
    public bool IsEmpty => !IsLoading && WasRead && Cards.Count == 0;

    /// <summary>Gets why the last read failed, or null.</summary>
    public string? Problem
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets why the last answer didn't count.</summary>
    public TapNote Refused { get; } = new();

    /// <summary>Gets what reads again.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Gets how far into Sindri's history the last read reaches.</summary>
    internal long Head { get; private set; } = LiveReads.NotRead;

    private bool WasRead { get; set; }

    /// <summary>Gets whether a person is busy with the cards, as the view sees it.</summary>
    internal HandsOn Hands { get; } = new();

    /// <summary>A finger landed on the cards.</summary>
    /// <param name="finger">Which one.</param>
    internal void Landed(int finger) => Hands.Down(finger, _list.JustMoved);

    /// <inheritdoc />
    void IPhoneTab.Shown(bool on)
    {
        if (!on)
        {
            Hands.Left();
            Hold(Hands.Any);
        }
    }

    /// <summary>A person touches a card or types in one, or is done.</summary>
    /// <param name="on">Whether the cards must stay where they are.</param>
    internal void Hold(bool on)
    {
        _list.Hold(on);
        Panes.Update();
        OnChanged(nameof(IsEmpty));
    }

    /// <summary>Reads what waits.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        var generation = ++_generation;
        IsLoading = !WasRead && Kept is null;
        var turn = _snapshots.Turn;
        var rows = await _api.NeedsYouIfChanged(_address(), CancellationToken.None).ConfigureAwait(true);
        var listed = await Unjoined(rows).ConfigureAwait(true);
        if (generation != _generation)
        {
            // A read that began later says what is true now.
            return;
        }

        IsLoading = false;
        if (rows.IsError || listed.IsError)
        {
            Problem = (rows.IsError ? rows.Error : listed.Error).Message;
            return;
        }

        WasRead = true;
        Head = rows.Value.AsOf.Cursor;
        (Problem, Kept) = (null, null);
        Keep(rows.Value.Rows, listed.Value, turn);
        var (previous, badge) = (_questions, Badge);
        _questions = new(StringComparer.Ordinal);
        _list.Follow([.. rows.Value.Rows.Select(row => Question(row, previous) ?? Card(row, Joined(row, listed.Value)))]);
        Unseat(rows.Value.Rows);
        Panes.Update();
        OnChanged(nameof(IsEmpty));
        if (!string.Equals(Badge, badge, StringComparison.Ordinal))
        {
            OnChanged(nameof(Badge));
        }

        await Settle(rows.Value.Rows, generation).ConfigureAwait(true);
    }

    // why: a decision row carries its decision (#2789); the list is read only for a Sindri from before that, and after the rows, so it is never older than they are
    private async Task<Result<Dictionary<string, NeedsYouDecisionView>>> Unjoined(Result<NeedsYouList> rows)
    {
        var none = new Dictionary<string, NeedsYouDecisionView>(StringComparer.Ordinal);
        if (rows.IsError || !rows.Value.Rows.Any(static r => r.Decision is null && string.Equals(r.Kind, NeedsYouKinds.Decision, StringComparison.Ordinal)))
        {
            return none;
        }

        var read = await _api.Decisions(_address(), pending: true, item: null, CancellationToken.None).ConfigureAwait(true);
        return read.IsError
            ? read.Error
            : read.Value.Decisions.ToDictionary(static d => d.Id, static d => new NeedsYouDecisionView(d.Id, d.Question, d.FiledBy, d.Recommended, d.Options), StringComparer.Ordinal);
    }

    // The one note of a row, for every card that row has had.
    private TapNote Why(string row)
    {
        if (!_why.TryGetValue(row, out var note))
        {
            _why[row] = note = new TapNote();

            // why: beside the list a card that isn't picked isn't drawn, so its row says that it has a reason
            note.PropertyChanged += (_, _) => Panes.Update();
        }

        return note;
    }

    // Says why a sent answer didn't count: a question Sindri itself refused on its card while that waits, everything else at the bottom.
    private void Say(string row, Error failed)
    {
        var why = failed.Message;

        // why: a dropped connection or an unreadable key is about no card, and a decision Sindri refused goes at the next read with its card
        var onCard = row.StartsWith("question:", StringComparison.Ordinal)
            && failed.Code.StartsWith("SND-", StringComparison.Ordinal) && !failed.Code.StartsWith("SND-UI-", StringComparison.Ordinal);
        if (!onCard || !_list.Shown.Any(c => string.Equals(c.Id, row, StringComparison.Ordinal)))
        {
            Refused.Text = why;
            return;
        }

        Why(row).Text = why;
        _list.Grew();
    }

    // A reason whose row has gone would be on no card: it moves to the line at the bottom.
    private void Unseat(IReadOnlyList<NeedsYouRowView> waiting)
    {
        foreach (var (row, note) in _why.Where(why => why.Value.Text is not null && !waiting.Any(w => string.Equals(w.Id, why.Key, StringComparison.Ordinal))).ToList())
        {
            (Refused.Text, note.Text) = (note.Text, null);
        }
    }

    private NeedsYouCard Card(NeedsYouRowView row, NeedsYouDecisionView? decision)
    {
        var highRisk = row.HighRisk != false;
        // why: the risk comes before every text an agent wrote, so no text can make a risky card read like the harmless one it replaces
        var key = string.Join(
            '\n',
            [row.Id, highRisk ? "risky" : "safe", decision?.Id, .. decision?.Options.Select(static o => $"{o.Id}:{o.RejectLike}:{o.Label}") ?? [], decision?.Question, row.Title, row.Reason]);
        return new(
            row.Title,
            row.Reason,
            decision?.Question,
            decision is null ? [] : [.. decision.Options.OrderBy(static o => o.RejectLike ? 0 : 1).Select(o => Choice(decision.Id, o, new NeedsYouTap(row.Id, key, row.Title, o.Label, highRisk && !o.RejectLike)))])
        {
            Id = row.Id,
            Key = key,
            Why = Why(row.Id),
        };
    }

    // A yes asks for the phone's owner unless Sindri says the row is not high risk. No risk sent counts as high. Sindri sends no risk for a workflow's question,
    // so each answer to one asks too.
    private NeedsYouChoice Choice(string decision, DecisionOptionView option, NeedsYouTap tap) => new(option.Label, !option.RejectLike, new PhoneCommand(() => Send(
        tap,
        async () => await _api.Decide(_address(), decision, new DecideRequest(option.Id, Note: null), CancellationToken.None).ConfigureAwait(true) is { IsError: true } failed ? failed.Error : null)));

    // One send at a time, never again by itself.
    private async Task Send(NeedsYouTap tap, Func<Task<Error?>> call)
    {
        if (_answering)
        {
            return;
        }

        _answering = true;
        Refused.Text = null;
        foreach (var note in _why.Values)
        {
            note.Text = null;
        }

        try
        {
            if (!await Counts(tap).ConfigureAwait(true))
            {
                return;
            }

            var failed = await call().ConfigureAwait(true);
            if (failed is null)
            {
                _list.Answered(tap.Row, tap.Card);
            }

            Hold(Hands.Any);
            await Load().ConfigureAwait(true);
            if (failed is not null)
            {
                Say(tap.Row, failed);
            }
        }
        finally
        {
            // Not simply let go: the person may still be typing.
            Hold(Hands.Any);
            _answering = false;
        }
    }

    // A tap counts for the card it was shown on, as it was shown. The owner check names that card; without the check, a list that just moved makes the tap doubtful.
    private async Task<bool> Counts(NeedsYouTap tap)
    {
        if (!tap.AsksOwner && (Hands.Doubtful || _list.JustMoved))
        {
            Refused.Text = PhoneLabels.ListMoved;
            return false;
        }

        if (tap.AsksOwner && !await _owner.Unlock(UnlockMethod.Biometrics, PhoneLabels.Confirm(tap.Choice, tap.Title), CancellationToken.None).ConfigureAwait(true))
        {
            Refused.Text = _owner.IsAvailable ? null : PhoneLabels.NoPasscode;
            return false;
        }

        // The list may have been read again while the finger or the question was there.
        if (!_list.StillWaits(tap.Card))
        {
            Refused.Text = PhoneLabels.CardGone;
            return false;
        }

        return true;
    }
}
