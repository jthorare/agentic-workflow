using System.Globalization;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The one line on Home and on the board that says many agents ended at once, with the button that brings back those that can (issue 7063). After the press it says how many are back,
/// and who is not. It goes away when all are back and nobody needs the person, or when the person said "Not now" to these agents.
/// </summary>
/// <param name="url">The API's address, or null while Sindri isn't reached.</param>
/// <param name="api">The API.</param>
/// <param name="clock">The clock.</param>
/// <param name="say">Says one sentence that outlives the line.</param>
internal sealed class EndedTogetherViewModel(Func<Uri?> url, ISindriApi api, TimeProvider clock, Action<string> say) : ObservableObject
{
    /// <summary>How long after an event the line is read once more: Sindri takes a moment to be sure that an agent is gone.</summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromSeconds(15);

    private EndedAgentsView _shown = new();
    private string? _dismissed;
    private bool _waits;
    private CancellationToken _life;

    /// <summary>Told which agents the person said "Not now" to, to remember it.</summary>
    internal Action<string>? Dismissed { get; init; }

    /// <summary>True while there is something to say.</summary>
    public bool HasAgents { get; private set => Set(ref field, value); }

    /// <summary>What happened.</summary>
    public string Text { get; private set => Set(ref field, value); } = Labels.Sindri;

    /// <summary>The button's words.</summary>
    public string Button { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True while the button can bring an agent back.</summary>
    public bool CanBringBack { get; private set => Set(ref field, value); }

    /// <summary>The other button's words.</summary>
    public string DismissText { get; private set => Set(ref field, value); } = Labels.EndedTogetherDismiss;

    /// <summary>Why the press did nothing, or empty.</summary>
    public string Problem { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True while the press is on its way.</summary>
    public bool IsSending { get; private set => Set(ref field, value); }

    /// <summary>Takes back the agents the person said "Not now" to in an earlier run of the app.</summary>
    /// <param name="group">Their time, or null.</param>
    internal void Restore(string? group)
    {
        _dismissed = group;
        Show(_shown);
    }

    /// <summary>Reads the line now, once more after <see cref="Settle"/>, and then on while agents are still to come.</summary>
    internal async Task Follow(CancellationToken cancellationToken)
    {
        _life = cancellationToken;
        if (!IsSending)
        {
            await Read(cancellationToken).ConfigureAwait(true);
        }

        ReadAgain(cancellationToken);
    }

    private void ReadAgain(CancellationToken cancellationToken)
    {
        if (!_waits)
        {
            _waits = true;
            _ = Again(cancellationToken);
        }
    }

    private async Task Again(CancellationToken cancellationToken)
    {
        try
        {
            do
            {
                await Task.Delay(Settle, clock, cancellationToken).ConfigureAwait(true);
                await Read(cancellationToken).ConfigureAwait(true);
            }
            while (_shown.Coming > 0);
        }
        catch (OperationCanceledException)
        {
            // the connection ended; the next one reads again
        }
        finally
        {
            _waits = false;
        }
    }

    // why: a failed read, as from an older Sindri without the route, keeps what is shown
    private async Task Read(CancellationToken cancellationToken)
    {
        if (url() is { } address && await api.EndedAgents(address, cancellationToken).ConfigureAwait(true) is { IsSuccess: true } read)
        {
            Show(read.Value);
        }
    }

    /// <summary>Asks the agents back that can come back, and says how far that is.</summary>
    internal async Task BringBack(CancellationToken cancellationToken)
    {
        if (IsSending || url() is not { } address || _shown.At is not { } at)
        {
            return;
        }

        IsSending = true;
        Problem = string.Empty;
        try
        {
            var sent = await api.BringAgentsBack(address, new BringAgentsBackBody(at), cancellationToken).ConfigureAwait(true);
            if (sent.IsError)
            {
                Problem = sent.Error.Message;
                return;
            }

            if (sent.Value.Cards is not { Count: > 0 })
            {
                say(Labels.EndedTogetherNobody);
            }

            await Read(cancellationToken).ConfigureAwait(true);
            ReadAgain(_life);
        }
        finally
        {
            IsSending = false;
        }
    }

    /// <summary>Leaves these agents ended and takes the line away. Each card still has its own Resume.</summary>
    internal void Dismiss()
    {
        if (Group(_shown) is { } group)
        {
            _dismissed = group;
            Dismissed?.Invoke(group);
            Show(_shown);
        }
    }

    private void Show(EndedAgentsView view)
    {
        _shown = view;
        var count = view.Cards?.Count ?? 0;
        var shows = view.Ended > 0 && view.At is not null && !string.Equals(Group(view), _dismissed, StringComparison.Ordinal);
        if (shows && view.At is { } at)
        {
            Text = Labels.EndedTogether(view, TimeZoneInfo.ConvertTime(at, clock.LocalTimeZone), clock.GetLocalNow());
            Button = Labels.BringBackAgents(count);
            DismissText = count > 0 ? Labels.EndedTogetherDismiss : Labels.EndedTogetherHide;
        }

        CanBringBack = shows && count > 0;
        HasAgents = shows;
        if (!shows)
        {
            Text = Labels.Sindri;
            Problem = string.Empty;
        }
    }

    // why: with the number that did not come back, so a line that was hidden shows again when one more agent does not
    private static string? Group(EndedAgentsView view) => view.At is not { } at ? null
        : at.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
            + (view.Failed is { Count: > 0 } failed ? string.Create(CultureInfo.InvariantCulture, $" {failed.Count}") : string.Empty);
}
