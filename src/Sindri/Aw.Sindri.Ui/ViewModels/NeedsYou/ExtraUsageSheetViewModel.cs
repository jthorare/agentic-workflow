using System.Globalization;
using Aw.Sindri.Contracts.Quota;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>
/// The sheet for an agent at the daily budget (issue 5696). It shows one launch at a time, the oldest ask first, and goes to the next after an answer or when the time
/// runs out. It never covers another sheet: it waits until that one closes.
/// </summary>
/// <param name="api">Sindri's API.</param>
/// <param name="url">Where it answers, or null.</param>
/// <param name="clock">The clock of the countdown.</param>
internal sealed class ExtraUsageSheetViewModel(ISindriApi api, Func<Uri?> url, TimeProvider clock) : ObservableObject, IDisposable
{
    private static readonly TimeSpan _tick = TimeSpan.FromSeconds(1);

    private readonly UiContext _ui = new();
    private readonly HashSet<(string Launch, DateTimeOffset AskedAt)> _closed = [];
    private IReadOnlyList<ExtraUsageView> _asks = [];
    private ExtraUsageView? _current;
    private string? _opened;   // the launch a press on a chip asked for, in any state
    private ITimer? _timer;
    private bool _covered;
    private bool _sending;

    /// <summary>Raised when a press opened the sheet: only then does it take the keyboard.</summary>
    internal event EventHandler? FocusRequested;

    /// <summary>Raised when the sheet goes from one launch to another: a keyboard on "Allow" must not answer for the next one.</summary>
    internal event EventHandler? Moved;

    /// <summary>True while the sheet is on screen.</summary>
    public bool IsShown { get; private set => Set(ref field, value); }

    /// <summary>What the agent needs.</summary>
    public string NeedsText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The countdown, or what was decided.</summary>
    public string StateText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>How many more agents wait; empty for none.</summary>
    public string MoreText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The most the one request may cost, as the owner typed it.</summary>
    public string MaxText { get; set => Set(ref field, value); } = string.Empty;

    /// <summary>Why no other agent can take over; empty when one can.</summary>
    public string FallbackNote { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Why the last answer wasn't taken; empty otherwise.</summary>
    public string Error { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when another agent can take over.</summary>
    public bool CanFallback { get; private set => Set(ref field, value); }

    /// <summary>Reads the waiting launches again.</summary>
    /// <param name="at">Where Sindri answers.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the sheet is drawn.</returns>
    internal async Task Refresh(Uri at, CancellationToken cancellationToken)
    {
        var read = await api.ExtraUsage(at, cancellationToken).ConfigureAwait(true);
        if (read.IsSuccess)   // why: after a failed read the last list stays, as on every page
        {
            _asks = read.Value.Asks;
            Draw();
        }
    }

    /// <summary>Opens the sheet on one launch and moves the keyboard to it.</summary>
    /// <param name="launch">The launch.</param>
    internal void Open(string launch)
    {
        _opened = launch;
        Draw();
        if (IsShown)
        {
            FocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Hides every ask that waits now. They still pause by themselves, and a chip opens them again.</summary>
    internal void Close()
    {
        _closed.UnionWith(_asks.Select(static a => (a.LaunchId, a.AskedAt)));
        _opened = null;
        Draw();
    }

    /// <summary>Says whether another sheet is on screen.</summary>
    /// <param name="covered">True while one is.</param>
    internal void SetCovered(bool covered)
    {
        _covered = covered;
        Draw();
    }

    /// <summary>Sends an answer for the launch on the sheet.</summary>
    /// <param name="action">Pause, Fallback or Approve.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the answer is drawn.</returns>
    internal async Task Answer(string action, CancellationToken cancellationToken)
    {
        if (_sending || _current is not { } ask)
        {
            return;
        }

        Error = string.Empty;
        long? max = null;
        if (string.Equals(action, ExtraUsageDecisionBody.Approve, StringComparison.Ordinal) && (max = MicroUsd(MaxText)) is null)
        {
            Error = Labels.ExtraUsageBadAmount;
            return;
        }

        if (url() is not { } at)
        {
            Error = Labels.ExtraUsageNotRunning;
            return;
        }

        _sending = true;
        try
        {
            var answer = await api.DecideExtraUsage(at, new ExtraUsageDecisionBody(ask.LaunchId, action, max), cancellationToken).ConfigureAwait(true);
            if (answer.IsError)
            {
                Error = ModelPickerViewModel.FailureText(answer.Error);
                return;
            }

            _asks = [.. _asks.Select(a => string.Equals(a.LaunchId, ask.LaunchId, StringComparison.Ordinal) ? answer.Value : a)];
            _opened = null;
        }
        finally
        {
            _sending = false;
            Draw();
        }
    }

    public void Dispose() => _timer?.Dispose();

    private static long? MicroUsd(string text) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
            CultureInfo.InvariantCulture, out var usd)
            && usd is > 0 and <= 1_000_000m
            ? decimal.ToInt64(decimal.Round(usd * 1_000_000m, 0, MidpointRounding.AwayFromZero))
            : null;

    private void Draw()
    {
        var now = clock.GetUtcNow();
        var waiting = _asks.Where(a => Waits(a, now) && !_closed.Contains((a.LaunchId, a.AskedAt))).ToList();
        var next = _asks.FirstOrDefault(a => string.Equals(a.LaunchId, _opened, StringComparison.Ordinal))
            ?? waiting.Find(a => string.Equals(a.LaunchId, _current?.LaunchId, StringComparison.Ordinal))
            ?? waiting.FirstOrDefault();
        if (next is null)
        {
            _current = null;
            Error = string.Empty;
        }
        else
        {
            Show(next, now);
            MoreText = Labels.ExtraUsageMore(waiting.Count(a => !ReferenceEquals(a, next)));
        }

        IsShown = next is not null && !_covered;
        Tick(waiting.Count > 0);
    }

    private void Show(ExtraUsageView ask, DateTimeOffset now)
    {
        var moved = _current is { } before && !string.Equals(before.LaunchId, ask.LaunchId, StringComparison.Ordinal);
        // why: a refresh must not write over the amount the owner types
        if (!string.Equals(_current?.LaunchId, ask.LaunchId, StringComparison.Ordinal) || _current?.NeededMicroUsd != ask.NeededMicroUsd)
        {
            MaxText = Labels.Amount(ask.NeededMicroUsd);
            Error = string.Empty;
        }

        _current = ask;
        NeedsText = Labels.ExtraUsageNeeds(VisibleText.Clean(ask.Name), ask.NeededMicroUsd);
        FallbackNote = VisibleText.Clean(ask.FallbackLockedBy);
        CanFallback = ask.FallbackLockedBy is null;
        StateText = ask.State switch
        {
            ExtraUsageView.Approved => Labels.ExtraUsageApprovedLine,
            ExtraUsageView.Fallback => Labels.ExtraUsageFallbackLine,
            ExtraUsageView.Paused => Labels.ExtraUsagePausedLine,
            _ => Waits(ask, now) ? Labels.ExtraUsageCountdown(ask.ExpiresAt - now) : Labels.ExtraUsageUnansweredLine,
        };
        if (moved)
        {
            Moved?.Invoke(this, EventArgs.Empty);
        }
    }

    // The countdown runs on the clock: no event comes when the time is up.
    private void Tick(bool on)
    {
        if (on)
        {
            _timer ??= clock.CreateTimer(_ => _ui.PostOrInline(Draw), state: null, _tick, _tick);
        }
        else
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    private static bool Waits(ExtraUsageView ask, DateTimeOffset now) =>
        string.Equals(ask.State, ExtraUsageView.Asking, StringComparison.Ordinal) && ask.ExpiresAt > now;
}
