using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the line over the tabs says while the link isn't up, and whether it has been so for long.</summary>
/// <param name="hasNetwork">Whether the phone has a network now. Null: it has.</param>
/// <param name="clock">Times how long the link has been away. Null: the system's.</param>
/// <param name="tryNow">What "Try again" does while the link is being made again. Null: nothing.</param>
#pragma warning disable CA1001 // why: the count's source is disposed when the link is up, and when the app or the frame goes
internal sealed class AwayBanner(Func<bool>? hasNetwork = null, TimeProvider? clock = null, Func<Task>? tryNow = null)
#pragma warning restore CA1001
{
    /// <summary>How long the link may be away before the banner says why and offers a try.</summary>
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(20);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Func<bool> _hasNetwork = hasNetwork ?? (static () => true);
    private LinkState _state = LinkState.Idle;
    private bool _away;
    private CancellationTokenSource? _counting;
    private LinkFailure? _why;   // the last known reason since the link was last up

    /// <summary>Gets or sets who is told that the link has now been away for long.</summary>
    internal Action? Long { get; set; }

    /// <summary>
    /// Gets a value indicating whether it has been away for long enough that the banner says why. It stays so until the link is up, so the banner keeps its height.
    /// </summary>
    internal bool Late { get; private set; }

    /// <summary>Gets the clock it counts with.</summary>
    internal TimeProvider Clock => _clock;

    internal Task TryNow() => tryNow?.Invoke() ?? Task.CompletedTask;

    /// <summary>Follows the link.</summary>
    /// <param name="state">Where it stands.</param>
    internal void Follow(LinkState state)
    {
        _state = state;
        if (state.Phase == LinkPhase.Connected)
        {
            StopCounting();
            (Late, _why) = (false, null);
            return;
        }

        // why: a reason from before the app left the screen says nothing about now
        if (!_away)
        {
            _why = Reason(state);
        }

        Late |= state.Phase == LinkPhase.Failed;
        Count();
    }

    // why: a reconnecting link says what holds now, also when that is nothing; its other states say nothing about the reason
    private LinkFailure? Reason(LinkState state) => state switch
    {
        { KeyUnusable: true } => null,
        { Phase: LinkPhase.Reconnecting } => state.LastTry,
        _ => state.LastTry ?? (state.Failure == LinkFailure.ConnectionLost ? null : state.Failure) ?? _why,
    };

    /// <summary>The app left the screen, or came back.</summary>
    /// <param name="away">True while it is not on the screen.</param>
    internal void Away(bool away)
    {
        _away = away;
        if (away)
        {
            // why: nothing dials off the screen, so that time counts for nothing
            StopCounting();
            (Late, _why) = (false, null);
        }
        else
        {
            Count();
        }
    }

    /// <summary>Gives the banner's words, or null while the link is up.</summary>
    /// <param name="name">The computer's name.</param>
    /// <returns>The words.</returns>
    internal string? Words(string name) => _state switch
    {
        { Phase: LinkPhase.Connected } => null,
        { Phase: LinkPhase.Idle } => PhoneLabels.NotConnected,
        { Phase: LinkPhase.Failed } => Over(),
        _ => Trying(name),
    };

    // why: the link's own line may be the ssh library's text, which can name an address, so it is never shown here
    private string Over()
    {
        var failure = _state.Failure ?? LinkFailure.Other;
        var network = failure == LinkFailure.Unreachable || (failure == LinkFailure.ConnectionLost && _state.LastTry is not null);
        if (network && NoNetwork)
        {
            return PhoneLabels.NoNetwork;
        }

        if (_state.KeyUnusable)
        {
            return PhoneLabels.Lost(PhoneLabels.KeyUnusable);
        }

        return PhoneLabels.Lost(FailureText.Short(failure == LinkFailure.ConnectionLost ? _state.LastTry ?? failure : failure));
    }

    private string Trying(string name)
    {
        // why: neither is a reason to wait 20 seconds for: both are certain, and the person can act on them now
        if (NoNetwork)
        {
            return PhoneLabels.NoNetwork;
        }

        if (_state.KeyUnusable)
        {
            return PhoneLabels.StillReconnecting(name, PhoneLabels.KeyUnusable);
        }

        if (!Late)
        {
            return PhoneLabels.Reconnecting(name);
        }

        // why: a reason is said only once a try has failed with it
        return PhoneLabels.StillReconnecting(name, _why is { } why ? FailureText.Short(why) : PhoneLabels.NoAnswerYet);
    }

    private bool NoNetwork => !_hasNetwork();

    // One count from the moment the link is first not up: a try that fails starts no new one.
    private void Count()
    {
        if (_counting is not null || _away || Late || _state.Phase is LinkPhase.Connected or LinkPhase.Idle)
        {
            return;
        }

        _counting = new CancellationTokenSource();
        _ = SayWhyLater(_counting.Token);
    }

    private void StopCounting()
    {
        _counting?.Cancel();
        _counting?.Dispose();
        _counting = null;
    }

    private async Task SayWhyLater(CancellationToken ended)
    {
        await Task.Delay(_patience, _clock, ended).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!ended.IsCancellationRequested)
        {
            Late = true;
            Long?.Invoke();
        }
    }
}
