using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Http;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>Reading what runs. A tap that only reads shows that it looks, and sends nothing.</summary>
internal sealed partial class PhoneMateViewModel
{
    // why: an answer that comes at once must not leave the screen as if the tap did nothing
    private static readonly TimeSpan _shortestLook = TimeSpan.FromSeconds(1);

    private CancellationTokenSource? _looking;

    /// <summary>Gets a value indicating whether a tap that only reads is looking.</summary>
    public bool IsChecking
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(ActionLabel));
            OnChanged(nameof(ShowsAction));
            OnChanged(nameof(IsWaiting));
            OnChanged(nameof(WaitingName));
        }
    }

    /// <summary>Gets a value indicating whether something is on its way, so that the page shows that it moves.</summary>
    public bool IsWaiting => IsStarting || IsChecking;

    /// <summary>Gets what a screen reader calls that movement.</summary>
    public string WaitingName => IsChecking ? "Checking" : "Starting";

    /// <summary>Reads where the Mate stands. A failed read keeps the terminal and offers only "Try again".</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is in.</returns>
    internal async Task Refresh(CancellationToken cancellationToken)
    {
        if (IsStarting)
        {
            return;
        }

        var (asked, read) = (_answers, ++_reads);
        var answer = await _read(cancellationToken).ConfigureAwait(true);
        // why: a read that started before a restart would put the old session's state back
        if (asked != _answers || IsStarting || !IsLatest(read))
        {
            return;
        }

        Hear(answer);
    }

    private async Task Check()
    {
        var looking = _looking = new CancellationTokenSource();
        var ended = looking.Token;
        IsChecking = true;
        try
        {
            var seen = Task.Delay(_shortestLook, Clock, ended);
            var read = ++_reads;
            var answer = await _read(ended).WaitAsync(ended).ConfigureAwait(true);
            await seen.ConfigureAwait(true);
            // why: a start that answered meanwhile ended the look and knows more than this read, also when both waits were already over
            ended.ThrowIfCancellationRequested();
            if (IsLatest(read))
            {
                Hear(answer);
                SayWhereToLook(answer);
            }
        }
        catch (OperationCanceledException)
        {
            // why: the tab was left, the start answered or the read was cancelled; what was on the page still stands
        }
        finally
        {
            if (ReferenceEquals(_looking, looking))
            {
                EndLook();
            }
        }
    }

    // why: reads can answer out of order, and what a later one showed must stay
    private bool IsLatest(int read)
    {
        if (read < _latestShown)
        {
            return false;
        }

        _latestShown = read;
        return true;
    }

    private void SayWhereToLook(Result<MateStatusView> answer)
    {
        if (answer.IsError && string.Equals(answer.Error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal))
        {
            Message = MateWords.NoLook;
        }
    }

    private void EndLook()
    {
        if (_looking is not { } looking)
        {
            return;
        }

        _looking = null;
        looking.Cancel();
        looking.Dispose();
        IsChecking = false;
    }

    private void Hear(Result<MateStatusView> answer)
    {
        if (answer.IsError)
        {
            // why: a Start drawn from a state that couldn't be read would be a guess
            (_unread, IsAsking) = (true, false);
            Message = answer.Error.LacksRoute() ? MateWords.Older : "Couldn't read the Mate: " + answer.Error.Message;
            Relabel();
            return;
        }

        Take(answer.Value);
    }
}
