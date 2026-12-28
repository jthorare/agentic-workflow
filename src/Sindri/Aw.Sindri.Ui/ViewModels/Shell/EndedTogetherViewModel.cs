using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The one line on Home and on the board that says many agents ended at once, with the button that brings back those that were at work (issue 7063).
/// It goes away when nothing is left to bring back, or when the person said "Not now" to these agents.
/// </summary>
/// <param name="url">The API's address, or null while Sindri isn't reached.</param>
/// <param name="api">The API.</param>
/// <param name="clock">The clock.</param>
/// <param name="done">Told how many agents come back.</param>
internal sealed class EndedTogetherViewModel(Func<Uri?> url, ISindriApi api, TimeProvider clock, Action<int> done) : ObservableObject
{
    /// <summary>How long after an event the line is read once more: Sindri takes a moment to be sure that an agent is gone.</summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromSeconds(15);

    private EndedAgentsView _shown = new();
    private string? _dismissed;
    private bool _waits;

    /// <summary>Told which agents the person said "Not now" to, to remember it.</summary>
    internal Action<string>? Dismissed { get; init; }

    /// <summary>True while there are agents to bring back.</summary>
    public bool HasAgents { get; private set => Set(ref field, value); }

    /// <summary>What happened.</summary>
    public string Text { get; private set => Set(ref field, value); } = Labels.Sindri;

    /// <summary>The button's words.</summary>
    public string Button { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The other button's words.</summary>
    public string DismissText { get; } = Labels.EndedTogetherDismiss;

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

    /// <summary>Reads the line now, and once more after <see cref="Settle"/>.</summary>
    internal async Task Follow(CancellationToken cancellationToken)
    {
        await Read(cancellationToken).ConfigureAwait(true);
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
            await Task.Delay(Settle, clock, cancellationToken).ConfigureAwait(true);
            await Read(cancellationToken).ConfigureAwait(true);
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
        if (!IsSending && url() is { } address && await api.EndedAgents(address, cancellationToken).ConfigureAwait(true) is { IsSuccess: true } read)
        {
            Show(read.Value);
        }
    }

    /// <summary>Brings back the agents that were at work.</summary>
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

            Show(new EndedAgentsView());
            done(sent.Value.Cards?.Count ?? 0);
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
        var atWork = view.Cards?.Count ?? 0;
        var shows = atWork > 0 && view.At is not null && !string.Equals(Group(view), _dismissed, StringComparison.Ordinal);
        if (shows && view.At is { } at)
        {
            Text = Labels.EndedTogether(view.Ended, atWork, TimeZoneInfo.ConvertTime(at, clock.LocalTimeZone), clock.GetLocalNow(), view.TerminalsClosed);
            Button = Labels.BringBackAgents(atWork);
        }

        HasAgents = shows;
        if (!shows)
        {
            Text = Labels.Sindri;
            Problem = string.Empty;
        }
    }

    private static string? Group(EndedAgentsView view) => view.At?.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
}
