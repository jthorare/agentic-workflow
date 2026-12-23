using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The Needs You tab. What was read stays on the screen while the link is gone, with its buttons off. Nothing is kept on disk. An answer is sent once per tap:
/// after a call that failed the tab reads what Sindri holds, and never sends again by itself.
/// </summary>
internal sealed class NeedsYouViewModel : ObservableObject, IPhoneTab
{
    private readonly SindriApiClient _api;
    private readonly Func<Uri> _address;
    private readonly IAppLock _owner;
    private readonly SteadyCards _list;
    private readonly Dictionary<string, TapNote> _why = new(StringComparer.Ordinal);
    private Dictionary<string, NeedsYouCard> _questions = new(StringComparer.Ordinal);
    private bool _answering;
    private int _generation;

    internal NeedsYouViewModel(SindriApiClient api, Func<Uri> address, IAppLock owner, TimeProvider clock)
    {
        (_api, _address, _owner) = (api, address, owner);
        _list = new SteadyCards(clock);
        Reload = new PhoneCommand(Load);
    }

    /// <summary>Gets what waits.</summary>
    public IReadOnlyList<NeedsYouCard> Cards => _list.Shown;

    /// <inheritdoc />
    public string? Badge => _list.Waiting > 0 ? _list.Waiting.ToString(CultureInfo.InvariantCulture) : null;

    /// <inheritdoc />
    long? IPhoneTab.Head => Head;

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
        OnChanged(nameof(IsEmpty));
    }

    /// <summary>Reads what waits.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        var generation = ++_generation;
        IsLoading = !WasRead;
        var rows = await _api.NeedsYou(_address(), CancellationToken.None).ConfigureAwait(true);
        var decisions = await _api.Decisions(_address(), pending: true, item: null, CancellationToken.None).ConfigureAwait(true);
        if (generation != _generation)
        {
            // A read that began later says what is true now.
            return;
        }

        IsLoading = false;
        if (rows.IsError || decisions.IsError)
        {
            Problem = (rows.IsError ? rows.Error : decisions.Error).Message;
            return;
        }

        var open = decisions.Value.Decisions.ToDictionary(static d => d.Id, StringComparer.Ordinal);
        WasRead = true;
        Head = rows.Value.AsOf.Cursor;
        Problem = null;
        var previous = _questions;
        _questions = new(StringComparer.Ordinal);
        _list.Follow([.. rows.Value.Rows.Select(row => Question(row, previous) ?? Card(row, row.Subject is { } subject && open.TryGetValue(subject.Id, out var found) ? found : null))]);
        Unseat(rows.Value.Rows);
        OnChanged(nameof(IsEmpty));
        OnChanged(nameof(Badge));
    }

    // The one note of a row, for every card that row has had.
    private TapNote Why(string row)
    {
        if (!_why.TryGetValue(row, out var note))
        {
            _why[row] = note = new TapNote();
        }

        return note;
    }

    // Says why a sent answer didn't count: on the card of its row, or at the bottom when the row is gone.
    private void Say(string row, string why)
    {
        if (!_list.Shown.Any(c => string.Equals(c.Id, row, StringComparison.Ordinal)))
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

    private NeedsYouCard Card(NeedsYouRowView row, DecisionView? decision)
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

    // A workflow's question: the row's id is 'question:<slug>@<revision>:<occurrence>:<node>[:<item>]'. Its card stays while nothing on it changed.
    private NeedsYouCard? Question(NeedsYouRowView row, Dictionary<string, NeedsYouCard> previous)
    {
        if (!string.Equals(row.AnswerKind, "text", StringComparison.Ordinal) || row.Id.Split(':') is not ["question", var at, var occurrence, var node, .. var rest])
        {
            return null;
        }

        int? item = rest is [var text] && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        var offered = row.Choices ?? [];
        var key = QuestionKey(row, offered);
        if (previous.GetValueOrDefault(row.Id) is { } same && string.Equals(same.Key, key, StringComparison.Ordinal))
        {
            return _questions[row.Id] = same;
        }

        var run = $"{at}:{occurrence}";
        var card = Asked(row, key, offered, (shown, body) => Answer(new NeedsYouTap(row.Id, key, row.Title, shown, AsksOwner: true), run, node, body with { Item = item, Ask = row.Ask }));
        card.Reply = previous.GetValueOrDefault(row.Id)?.Reply ?? string.Empty;
        return _questions[row.Id] = card;
    }

    // why: as for a decision, the risk (Sindri sends none, so it is risky) comes before every text an agent wrote
    private static string QuestionKey(NeedsYouRowView row, IReadOnlyList<string> offered) => string.Join(
        '\n',
        [row.Id, "risky", row.Ask?.ToString(CultureInfo.InvariantCulture), row.TakesText ? "words" : "choices", offered.Count.ToString(CultureInfo.InvariantCulture), .. offered, row.Title, row.Reason]);

    // It is answered with one of its choices, in words, or either when the row says so. Any of them can be a yes, so each asks. The row's 'ask' goes back
    // with the answer, so Sindri can tell a question that changed.
    private NeedsYouCard Asked(NeedsYouRowView row, string key, IReadOnlyList<string> offered, Func<string, AnswerQuestionBodyView, Task> answer)
    {
        NeedsYouCard? card = null;
        // why: a command runs only after the statement below has set card
        card = new NeedsYouCard(row.Title, row.Reason, Question: null, Buttons(offered, (label, choice) => answer(label, new AnswerQuestionBodyView(Text: null, Choice: choice))))
        {
            Id = row.Id,
            Key = key,
            Why = Why(row.Id),
            SendReply = offered.Count > 0 && !row.TakesText
                ? null
                : new PhoneCommand(() => string.IsNullOrWhiteSpace(card!.Reply) ? Task.CompletedTask : answer(PhoneLabels.SendAnswer, new AnswerQuestionBodyView(card.Reply))),
        };
        return card;
    }

    // One button for each choice, none of them marked: Sindri doesn't say which changes nothing. A button shows its choice on one line; the answer is the choice as it is.
    private static IReadOnlyList<NeedsYouChoice> Buttons(IReadOnlyList<string> offered, Func<string, string, Task> answer) => [.. offered.Select(choice =>
    {
        var label = string.Join(' ', choice.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        return new NeedsYouChoice(label, IsYes: false, new PhoneCommand(() => answer(label, choice)));
    })];

    private Task Answer(NeedsYouTap tap, string run, string node, AnswerQuestionBodyView body) => Send(
        tap,
        async () => await _api.AnswerQuestion(_address(), run, node, body, CancellationToken.None).ConfigureAwait(true) is { IsError: true } failed ? failed.Error : null);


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
            Hold(on: false);
            await Load().ConfigureAwait(true);
            if (failed is not null)
            {
                Say(tap.Row, failed.Message);
            }
        }
        finally
        {
            Hold(on: false);
            _answering = false;
        }
    }

    // A tap counts for the card it was shown on, as it was shown. The owner check names that card; without the check, a list that just moved makes the tap doubtful.
    private async Task<bool> Counts(NeedsYouTap tap)
    {
        if (!tap.AsksOwner && _list.JustMoved)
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
