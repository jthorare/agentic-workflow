using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Home;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// The open decision of the card in the panel (issue 5251): what was seen, what is suggested and why, and one button per thing the server says can be done. A press only picks;
/// the effect and the target are named, and a second press sends the versions that were read, so a newer question, newer evidence or a moved card refuses it.
/// </summary>
/// <param name="api">Sindri.</param>
/// <param name="clock">For "until tomorrow".</param>
/// <param name="acted">Told after an act landed, so the board is read again.</param>
internal sealed class CardDecisionViewModel(ISindriApi api, TimeProvider clock, Action<Uri> acted) : ObservableObject
{
    private Uri? _url;
    private string? _id;
    private HomeAskView? _ask;
    private DecisionMove? _pending;
    private bool _sending;
    private int _reads;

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
        }
    } = string.Empty;

    /// <summary>True when some button takes the owner's words.</summary>
    public bool TakesText => Moves.Any(static m => m.NeedsText);

    /// <summary>True between a pick and its confirmation.</summary>
    public bool IsPending => _pending is not null;

    /// <summary>What the picked button would do, and to what.</summary>
    public string PendingText => _pending is { } move && _ask is { } ask ? Labels.CardDecisionPending(move.Effect, Target(ask.Target)) : string.Empty;

    /// <summary>False while an act is on its way.</summary>
    public bool CanSend => !_sending;

    /// <summary>Why the last press did nothing, or empty.</summary>
    public string ErrorText { get; private set; } = string.Empty;

    /// <summary>True when there is a refusal to show.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>What the last act did, or empty.</summary>
    public string DoneText { get; private set; } = string.Empty;

    /// <summary>True after an act landed.</summary>
    public bool HasDone => DoneText.Length > 0;

    /// <summary>Follows the panel's card: reads its decision, or shows none.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="id">The decision, or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the read is applied.</returns>
    internal async Task Follow(Uri? url, string? id, CancellationToken cancellationToken)
    {
        if (!string.Equals(id, _id, StringComparison.Ordinal))
        {
            (_id, _ask, _pending, Moves, ErrorText, DoneText, Text) = (id, null, null, [], string.Empty, string.Empty, string.Empty);
            Redraw();
        }

        _url = url;
        var asked = ++_reads;
        if (url is null || id is null)
        {
            return;
        }

        var read = await api.HomeRow(url, id, cancellationToken).ConfigureAwait(true);
        if (asked == _reads && !read.IsError)
        {
            Show(read.Value.Ask);
        }
    }

    /// <summary>Picks a button: names what it would do. Nothing is sent.</summary>
    /// <param name="move">The pressed button.</param>
    internal void Pick(DecisionMove move)
    {
        var blank = move.NeedsText && string.IsNullOrWhiteSpace(Text);
        (_pending, ErrorText, DoneText) = (blank ? null : move, blank ? Labels.CardDecisionNeedsText : string.Empty, string.Empty);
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

        _sending = true;
        Redraw();
        var sent = await api.ActOnDecision(url, id, Body(move, ask), cancellationToken).ConfigureAwait(true);
        _sending = false;
        if (string.Equals(id, _id, StringComparison.Ordinal))
        {
            Sent(sent);
        }

        if (!sent.IsError)
        {
            acted(url);
        }

        await Follow(_url, _id, cancellationToken).ConfigureAwait(true);
    }

    private void Sent(Result<DecisionActedView> sent)
    {
        _pending = null;
        if (sent.IsError)
        {
            ErrorText = Labels.InstanceRefused(sent.Error);
        }
        else
        {
            (DoneText, Text) = (BoardText.Clean(sent.Value.Effect), string.Empty);
        }

        Redraw();
    }

    private DecisionActBody Body(DecisionMove move, HomeAskView ask) => new(
        move.Action,
        ask.Expect,
        Choice: string.Equals(move.Action, "choose", StringComparison.Ordinal) ? move.Option : null,
        Text: move.NeedsText ? Text.Trim() : null,
        Until: string.Equals(move.Action, "defer", StringComparison.Ordinal) ? clock.GetUtcNow().AddDays(1) : null);

    // A newer question, newer evidence or a moved card drops the pick: it was made about something else.
    private void Show(HomeAskView? ask)
    {
        if (ask?.Expect != _ask?.Expect)
        {
            _pending = null;
            Moves = ask is null || !string.IsNullOrEmpty(ask.CannotAnswer) ? [] : [.. ask.Effects.Select(MoveOf)];
        }

        _ask = ask;
        Redraw();
    }

    private static DecisionMove MoveOf(HomeAskEffectView effect) => new(
        effect.Action,
        effect.Option,
        Labels.CardDecisionMove(effect.Action, effect.Option is { } option ? BoardText.Clean(option) : null),
        BoardText.Clean(effect.Effect),
        NeedsText: string.Equals(effect.Action, "clarify", StringComparison.Ordinal) || (string.Equals(effect.Action, "choose", StringComparison.Ordinal) && effect.Option is null));

    private static string Target(HomeAskTargetView target) => string.Join(
        " · ",
        new[] { target.CardTitle, target.Branch, target.Source + " " + target.Ref }.Where(static p => !string.IsNullOrWhiteSpace(p)).Select(static p => BoardText.Clean(p!)));

    /// <summary>Says again what is shown, also after the card's own question was read.</summary>
    internal void Redraw()
    {
        foreach (var name in new[]
        {
            nameof(HasAsk), nameof(IsShown), nameof(Question), nameof(Observed), nameof(HasObserved), nameof(Suggestion), nameof(HasSuggestion), nameof(Proof), nameof(HasProof), nameof(Log), nameof(HasLog),
            nameof(Cannot), nameof(HasCannot), nameof(Moves), nameof(TakesText), nameof(IsPending), nameof(PendingText), nameof(CanSend), nameof(ErrorText), nameof(HasError), nameof(DoneText), nameof(HasDone),
        })
        {
            OnChanged(name);
        }

        Redrawn?.Invoke(this, EventArgs.Empty);
    }
}
