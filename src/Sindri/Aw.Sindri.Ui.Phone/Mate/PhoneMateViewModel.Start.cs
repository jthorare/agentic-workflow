using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>A start or a restart that the person said yes to.</summary>
internal sealed partial class PhoneMateViewModel
{
    // how long a start may take before the page offers to stop waiting for it
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    private CancellationTokenSource? _waiting;
    private string _stillOpen = MateWords.StillStarting;

    /// <summary>Gets a value indicating whether the person stopped waiting for a start that has not answered yet. No other one is sent meanwhile.</summary>
    public bool IsStillOpen
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(ActionLabel));
            OnChanged(nameof(ShowsAction));
        }
    }

    /// <summary>Gets a value indicating whether a start has had no answer for a while.</summary>
    public bool IsSlow
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(ActionLabel));
            OnChanged(nameof(ShowsAction));
        }
    }

    /// <summary>Gets the clock.</summary>
    internal TimeProvider Clock { get; }

    private Task Restart()
    {
        if (_fresh && RestartFresh is { } fresh)
        {
            return Send(fresh, MateWords.Starting, MateWords.StillRestarting);
        }

        // why: what the screen shows may be old; only the Restart question may stop a Mate
        return IsStopped
            ? Send(_start, MateWords.Starting, MateWords.StillStarting)
            : Send(_restart, MateWords.Starting, MateWords.StillRestarting);
    }

    // One request that replaces or starts the Mate. It is sent once, and nothing else is sent while it is open.
    private async Task Send(Func<CancellationToken, Task<Result<MateStatusView>>> send, string says, string stillOpen)
    {
        IsAsking = false;
        IsStarting = true;
        Detach();
        (_failed, _cantTell) = (null, false);
        (Message, _stillOpen) = (says, stillOpen);
        try
        {
            var sent = send(CancellationToken.None);
            _waiting = new CancellationTokenSource();
            var slow = WarnWhenSlow(_waiting.Token);
            var answer = await sent.ConfigureAwait(true);
            EndWait();
            await slow.ConfigureAwait(true);
            Settle(answer);
        }
        finally
        {
            EndWait();
            (IsStarting, IsSlow) = (false, false);
        }

        if (_failed is null)
        {
            Attach();
            return;
        }

        // why: what the computer runs now is read, never guessed; the restart itself is not sent again
        await Refresh(CancellationToken.None).ConfigureAwait(true);
    }

    private void Settle(Result<MateStatusView> answer)
    {
        _answers++;
        EndLook(); // why: the answer is here, so there is nothing left to look for
        var gaveUp = IsStillOpen;
        if (gaveUp)
        {
            // why: it was given up on; its answer takes the place of the sentence that said so
            _failed = null;
            IsStillOpen = false;
        }

        Heard(answer, gaveUp);
    }

    private void Heard(Result<MateStatusView> answer, bool gaveUp)
    {
        // why: the person stopped waiting and a read has since found a Mate that runs, so a lost answer is no news
        // A restart is different: the Mate that runs may be the old one, so its lost answer is said.
        if (gaveUp && _stillOpen == MateWords.StillStarting && IsRunning && !_unread && answer.IsError && string.Equals(answer.Error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal))
        {
            Message = string.Empty;
        }
        else if (answer.IsError)
        {
            _cantTell = string.Equals(answer.Error.Code, CantTell, StringComparison.Ordinal);
            _failed = Message = Refused(answer.Error) ?? MateWords.NotStarted(answer.Error, _cantTell);
        }
        else
        {
            Take(answer.Value);
        }
    }

    private async Task WarnWhenSlow(CancellationToken ended)
    {
        await Task.Delay(_patience, Clock, ended).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!ended.IsCancellationRequested)
        {
            Message = MateWords.Slow;
            IsSlow = true;
        }
    }

    // why: its timer must not outlive the start, the tab or the person's wait
    private void EndWait()
    {
        _waiting?.Cancel();
        _waiting?.Dispose();
        _waiting = null;
    }

    // It reads what runs, and sends nothing again: the start it stops waiting for is still on its way.
    private Task GiveUp()
    {
        EndWait();
        _answers++;
        _failed = Message = _stillOpen;
        IsStillOpen = true;
        (IsStarting, IsSlow) = (false, false);
        return Check();
    }
}
