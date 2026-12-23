using System.Collections.ObjectModel;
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
    private readonly TimeProvider _clock;
    private readonly ObservableCollection<NeedsYouCard> _cards = [];
    private Dictionary<string, NeedsYouCard> _questions = new(StringComparer.Ordinal);
    private bool _answering;

    internal NeedsYouViewModel(SindriApiClient api, Func<Uri> address, IAppLock owner, TimeProvider clock)
    {
        (_api, _address, _owner) = (api, address, owner);
        _clock = clock;
        Reload = new PhoneCommand(Load);
    }

    /// <summary>Gets what waits.</summary>
    public IReadOnlyList<NeedsYouCard> Cards => _cards;

    /// <inheritdoc />
    public string? Badge => Cards.Count > 0 ? Cards.Count.ToString(CultureInfo.InvariantCulture) : null;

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

    /// <summary>Gets Sindri's own words for the last call that failed, or null.</summary>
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
    internal long Head { get; private set; }

    private bool WasRead { get; set; }

    /// <summary>A person touches a card or types in one, or is done.</summary>
    /// <param name="on">Whether the cards must stay where they are.</param>
    internal void Hold(bool on) => _ = (on, _clock);

    /// <summary>Reads what waits.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        IsLoading = !WasRead;
        var rows = await _api.NeedsYou(_address(), CancellationToken.None).ConfigureAwait(true);
        var decisions = await _api.Decisions(_address(), pending: true, item: null, CancellationToken.None).ConfigureAwait(true);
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
        _cards.Follow([.. rows.Value.Rows.Select(row => Question(row, previous) ?? Card(row, row.Subject is { } subject && open.TryGetValue(subject.Id, out var found) ? found : null))], static c => c.Key);
        OnChanged(nameof(IsEmpty));
        OnChanged(nameof(Badge));
    }

    private NeedsYouCard Card(NeedsYouRowView row, DecisionView? decision) => new(
        row.Title,
        row.Reason,
        decision?.Question,
        decision is null ? [] : [.. decision.Options.OrderBy(static o => o.RejectLike ? 0 : 1).Select(o => Choice(decision.Id, o, row.HighRisk != false))])
    {
        // why: the risk comes before every text an agent wrote, so no text can make a risky card read like the harmless one it replaces
        Key = string.Join(
            '\n',
            [row.Id, row.HighRisk != false ? "risky" : "safe", decision?.Id, .. decision?.Options.Select(static o => $"{o.Id}:{o.RejectLike}:{o.Label}") ?? [], decision?.Question, row.Title, row.Reason]),
    };

    // A workflow's question: the row's id is 'question:<slug>@<revision>:<occurrence>:<node>[:<item>]'. An answer in words can be a yes, so it asks too.
    private NeedsYouCard? Question(NeedsYouRowView row, Dictionary<string, NeedsYouCard> previous)
    {
        if (!string.Equals(row.AnswerKind, "text", StringComparison.Ordinal) || row.Id.Split(':') is not ["question", var at, var occurrence, var node, .. var rest])
        {
            return null;
        }

        int? item = rest is [var text] && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        var key = string.Join('\n', row.Id, row.Title, row.Reason);
        if (previous.GetValueOrDefault(row.Id) is { } same && string.Equals(same.Key, key, StringComparison.Ordinal))
        {
            return _questions[row.Id] = same;
        }

        NeedsYouCard? card = null;
        // why: the command runs only after this statement has set card
        card = new NeedsYouCard(row.Title, row.Reason, Question: null, [])
        {
            Key = key,
            Reply = previous.GetValueOrDefault(row.Id)?.Reply ?? string.Empty,
            SendReply = new PhoneCommand(() => Reply($"{at}:{occurrence}", node, item, card!.Reply)),
        };
        _questions[row.Id] = card;
        return card;
    }

    private Task Reply(string run, string node, int? item, string text) =>
        string.IsNullOrWhiteSpace(text)
            ? Task.CompletedTask
            : Send(asksOwner: true, async () => await _api.AnswerQuestion(_address(), run, node, new AnswerQuestionBodyView(text, item), CancellationToken.None).ConfigureAwait(true) is { IsError: true } failed ? failed.Error : null);

    private NeedsYouChoice Choice(string decision, DecisionOptionView option, bool highRisk) =>
        new(option.Label, !option.RejectLike, new PhoneCommand(() => Answer(decision, option, highRisk)));

    // A yes asks for the phone's owner unless Sindri says the row is not high risk. No risk sent counts as high.
    private Task Answer(string decision, DecisionOptionView option, bool highRisk) => Send(
        highRisk && !option.RejectLike,
        async () => await _api.Decide(_address(), decision, new DecideRequest(option.Id, Note: null), CancellationToken.None).ConfigureAwait(true) is { IsError: true } failed ? failed.Error : null);

    // One send at a time, never again by itself. Sindri sends no risk for a workflow's question, so each answer to one asks for the phone's owner.
    private async Task Send(bool asksOwner, Func<Task<Error?>> call)
    {
        if (_answering)
        {
            return;
        }

        _answering = true;
        try
        {
            if (asksOwner && !await _owner.Unlock(UnlockMethod.Biometrics, PhoneLabels.OpenSindri, CancellationToken.None).ConfigureAwait(true))
            {
                Problem = _owner.IsAvailable ? null : "This phone has no passcode, so it can't confirm a yes. Answer on the computer.";
                return;
            }

            var failed = await call().ConfigureAwait(true);
            await Load().ConfigureAwait(true);
            if (failed is not null)
            {
                Problem = failed.Message;
            }
        }
        finally
        {
            _answering = false;
        }
    }
}
