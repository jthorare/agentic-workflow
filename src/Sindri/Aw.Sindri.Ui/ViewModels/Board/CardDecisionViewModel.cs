using Aw.Kernel;
using Aw.Sindri.Contracts.Home;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// The open decision of the card in the panel (issue 5251): what was seen, what is suggested and why, and one button per thing the server says can be done. A press only picks;
/// the effect and the target are named, and a second press sends the versions that were read, so a newer question, newer evidence or a moved card refuses it.
/// </summary>
/// <param name="api">Sindri.</param>
/// <param name="clock">For "until tomorrow".</param>
/// <param name="acted">Told after an act landed, so the board is read again.</param>
internal sealed partial class CardDecisionViewModel(ISindriApi api, TimeProvider clock, Action<Uri> acted) : ObservableObject
{
    private HomeAskView? _ask;
    private DecisionMove? _pending;
    private bool _sending;
    private string _refusal = string.Empty;   // why the last pick did nothing

    /// <summary>Raised after anything shown changed.</summary>
    internal event EventHandler? Redrawn;

    /// <summary>Says whether the card already answers a run's question with its own buttons.</summary>
    internal Func<string?, bool>? OnCardFace { get; init; }

    /// <summary>True when there is a decision to show; a run's question the card's face answers isn't offered a second time.</summary>
    public bool HasAsk => _ask is not null && OnCardFace?.Invoke(_ask.Target.Run) != true;

    /// <summary>True while there is a decision, or something to say about the last press: a settled one keeps what it did on screen.</summary>
    public bool IsShown => HasAsk || HasDone || HasError;

    /// <summary>The question.</summary>
    public string Question => BoardText.CleanLines(_ask?.Decision ?? string.Empty);

    /// <summary>What was seen.</summary>
    public string Observed => BoardText.CleanLines(_ask?.Observed ?? string.Empty);

    /// <summary>True when something was seen.</summary>
    public bool HasObserved => Observed.Length > 0;

    /// <summary>The suggested option and its tradeoff; never picked for the owner.</summary>
    public string Suggestion => _ask?.Recommended is { } recommended ? Labels.CardDecisionSuggestion(BoardText.Clean(recommended), BoardText.Clean(_ask.Tradeoff ?? string.Empty)) : string.Empty;

    /// <summary>True when an option is suggested.</summary>
    public bool HasSuggestion => Suggestion.Length > 0;

    /// <summary>The proof, one line each.</summary>
    public string Proof => string.Join('\n', (_ask?.Proof ?? []).Select(BoardText.Clean));

    /// <summary>True when there is proof.</summary>
    public bool HasProof => Proof.Length > 0;

    /// <summary>Where the raw log is.</summary>
    public string Log => BoardText.Clean(_ask?.Log ?? string.Empty);

    /// <summary>True when there is a raw log.</summary>
    public bool HasLog => Log.Length > 0;

    /// <summary>Why it can't be answered here, or empty.</summary>
    public string Cannot => BoardText.Clean(_ask?.CannotAnswer ?? string.Empty);

    /// <summary>True when it can't be answered here.</summary>
    public bool HasCannot => Cannot.Length > 0;

    /// <summary>What was asked about this decision before, by whom and when; empty for none.</summary>
    public string Clarification => _ask?.Clarification is { } asked
        ? Labels.CardDecisionAsked(BoardText.Clean(asked.By), TimeZoneInfo.ConvertTime(asked.At, clock.LocalTimeZone), BoardText.CleanLines(asked.Text))
        : string.Empty;

    /// <summary>True when something was asked before.</summary>
    public bool HasClarification => Clarification.Length > 0;

    /// <summary>One button per effect the server offers.</summary>
    public IReadOnlyList<DecisionMove> Moves { get; private set; } = [];

    /// <summary>The owner's own words: an answer or what to clarify.</summary>
    public string Text
    {
        get;
        set
        {
            field = value;
            OnChanged(nameof(Text));
            OnChanged(nameof(PendingText));
        }
    } = string.Empty;

    /// <summary>True when some button takes the owner's words.</summary>
    public bool TakesText => Moves.Any(static m => m.NeedsText);

    /// <summary>True between a pick and its confirmation.</summary>
    public bool IsPending => _pending is not null;

    /// <summary>What the picked button would do, and to what.</summary>
    public string PendingText => _pending is { } move && _ask is { } ask
        ? Labels.CardDecisionPending(move.Effect, Target(ask.Target)) + (move.NeedsText || string.IsNullOrWhiteSpace(Text) ? string.Empty : "\n" + Labels.CardDecisionTextStays)
        : string.Empty;

    /// <summary>False while an act is on its way.</summary>
    public bool CanSend => !_sending;

    /// <summary>True when there is a refusal to show.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>What the last act did, or empty.</summary>
    public string DoneText { get; private set; } = string.Empty;

    /// <summary>True after an act landed.</summary>
    public bool HasDone => DoneText.Length > 0;

    /// <summary>Picks a button: names what it would do. Nothing is sent.</summary>
    /// <param name="move">The pressed button.</param>
    internal void Pick(DecisionMove move)
    {
        var blank = move.NeedsText && string.IsNullOrWhiteSpace(Text);
        DropRefusals();
        (_pending, _refusal, DoneText) = (blank ? null : move, blank ? Labels.CardDecisionNeedsText : string.Empty, string.Empty);
        Redraw();
    }

    /// <summary>Drops the pick.</summary>
    internal void Cancel()
    {
        _pending = null;
        Redraw();
    }

    /// <summary>Sends the pick, once, with the versions that were read.</summary>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that completes when Sindri answered and the decision was read again.</returns>
    internal async Task Confirm(CancellationToken cancellationToken)
    {
        if (_sending || _pending is not { } move || _ask is not { } ask || _url is not { } url || _id is not { } id)
        {
            return;
        }

        // why: the box may have been emptied after the pick
        if (move.NeedsText && string.IsNullOrWhiteSpace(Text))
        {
            Pick(move);
            return;
        }

        var (card, body) = (_card, Body(move, ask));
        _sending = true;
        Redraw();
        var sent = await api.ActOnDecision(url, id, body, cancellationToken).ConfigureAwait(true);
        _sending = false;
        Sent(sent, new SentAct(card, id, ask.Decision, body.Text));
        if (!sent.IsError || Unsure(sent.Error))
        {
            acted(url);
        }

        await Follow(_url, _card, _ids, cancellationToken).ConfigureAwait(true);
    }

    // why: a send that got no answer back may have arrived, so it must not read as a refusal that invites a second press
    private static bool Unsure(Error error) =>
        string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriUiErrors.BadAnswer.Code, StringComparison.Ordinal);

    // why: another card or decision may be shown by now, so what happened is kept with the decision it was sent for
    private void Sent(Result<DecisionActedView> sent, SentAct act)
    {
        if (string.Equals(act.Id, _id, StringComparison.Ordinal))
        {
            _pending = null;
        }

        if (sent.IsError)
        {
            _refused[act.Id] = new Refused(act.Card, act.Question, Unsure(sent.Error) ? Labels.CardDecisionUnsure(sent.Error) : Labels.InstanceRefused(sent.Error));
        }
        else
        {
            if (string.Equals(act.Card, _card, StringComparison.Ordinal))
            {
                DoneText = BoardText.Clean(sent.Value.Effect);
            }

            if (act.Text is { } words)
            {
                Forget(act.Id, words);
            }
        }

        Redraw();
    }

    private sealed record SentAct(string? Card, string Id, string Question, string? Text);

    private DecisionActBody Body(DecisionMove move, HomeAskView ask) => new(
        move.Action,
        ask.Expect,
        Choice: string.Equals(move.Action, "choose", StringComparison.Ordinal) ? move.Option : null,
        Text: move.NeedsText ? Text.Trim() : null,
        Until: string.Equals(move.Action, "defer", StringComparison.Ordinal) ? clock.GetUtcNow().AddDays(1) : null);

    private static DecisionMove MoveOf(HomeAskEffectView effect) => new(
        effect.Action,
        effect.Option,
        Labels.CardDecisionMove(effect.Action, effect.Option is { } option ? BoardText.Clean(option) : null),
        BoardText.Clean(effect.Effect),
        NeedsText: string.Equals(effect.Action, "clarify", StringComparison.Ordinal) || (string.Equals(effect.Action, "choose", StringComparison.Ordinal) && effect.Option is null));

    private static string Target(HomeAskTargetView target) => string.Join(
        " · ",
        new[] { target.CardTitle, target.Branch, target.Source + " " + target.Ref }.Where(static p => !string.IsNullOrWhiteSpace(p)).Select(static p => BoardText.Clean(p)));

    /// <summary>Says again what is shown, also after the card's own question was read.</summary>
    internal void Redraw()
    {
        foreach (var name in new[]
        {
            nameof(HasAsk), nameof(IsShown), nameof(Question), nameof(Observed), nameof(HasObserved), nameof(Suggestion), nameof(HasSuggestion), nameof(Proof), nameof(HasProof), nameof(Log), nameof(HasLog),
            nameof(Cannot), nameof(HasCannot), nameof(Clarification), nameof(HasClarification), nameof(Moves), nameof(TakesText), nameof(IsPending), nameof(PendingText), nameof(CanSend), nameof(ErrorText), nameof(HasError), nameof(DoneText), nameof(HasDone), nameof(MoreText), nameof(HasMore),
        })
        {
            OnChanged(name);
        }

        Redrawn?.Invoke(this, EventArgs.Empty);
    }
}
