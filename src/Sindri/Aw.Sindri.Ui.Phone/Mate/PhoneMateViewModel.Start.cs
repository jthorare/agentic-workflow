using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>A start or a restart that the person said yes to.</summary>
internal sealed partial class PhoneMateViewModel
{
    // how long a start may take before the page offers to stop waiting for it
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    private int _attempt;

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

    private async Task Restart()
    {
        IsAsking = false;
        IsStarting = true;
        Detach();
        (_failed, _cantTell) = (null, false);
        Message = MateWords.Starting;
        var attempt = ++_attempt;
        try
        {
            // why: what the screen shows may be old; only the Restart question may stop a Mate
            var sent = (IsStopped ? _start : _restart)(CancellationToken.None);
            _ = WarnWhenSlow(attempt);
            var answer = await sent.ConfigureAwait(true);
            _answers++;
            // why: the person stopped waiting for this one, so only a read says what it did
            if (attempt != _attempt)
            {
                await Refresh(CancellationToken.None).ConfigureAwait(true);
                return;
            }

            Heard(answer);
        }
        finally
        {
            if (attempt == _attempt)
            {
                (IsStarting, IsSlow) = (false, false);
            }
        }

        if (_failed is null)
        {
            Attach();
            return;
        }

        // why: what the computer runs now is read, never guessed; the restart itself is not sent again
        await Refresh(CancellationToken.None).ConfigureAwait(true);
    }

    private void Heard(Result<MateStatusView> answer)
    {
        if (answer.IsError)
        {
            _cantTell = string.Equals(answer.Error.Code, CantTell, StringComparison.Ordinal);
            _failed = Message = MateWords.NotStarted(answer.Error, _cantTell);
        }
        else
        {
            Take(answer.Value);
        }
    }

    private async Task WarnWhenSlow(int attempt)
    {
        await Task.Delay(_patience, Clock, CancellationToken.None).ConfigureAwait(true);
        if (attempt == _attempt && IsStarting)
        {
            Message = MateWords.Slow;
            IsSlow = true;
        }
    }

    // It reads what runs, and sends nothing again.
    private Task GiveUp()
    {
        _attempt++;
        _answers++;
        _failed = Message = MateWords.NoAnswer;
        (IsStarting, IsSlow) = (false, false);
        return Refresh(CancellationToken.None);
    }
}
