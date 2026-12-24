namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>A start or a restart that the person said yes to.</summary>
internal sealed partial class PhoneMateViewModel
{
    /// <summary>Gets the clock.</summary>
    internal TimeProvider Clock { get; }

    private async Task Restart()
    {
        IsAsking = false;
        IsStarting = true;
        Detach();
        (_failed, _cantTell) = (null, false);
        Message = MateWords.Starting;
        try
        {
            // why: what the screen shows may be old; only the Restart question may stop a Mate
            var answer = await (IsStopped ? _start : _restart)(CancellationToken.None).ConfigureAwait(true);
            _answers++;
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
        finally
        {
            IsStarting = false;
        }

        if (_failed is null)
        {
            Attach();
            return;
        }

        // why: what the computer runs now is read, never guessed; the restart itself is not sent again
        await Refresh(CancellationToken.None).ConfigureAwait(true);
    }
}
