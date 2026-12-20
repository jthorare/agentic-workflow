using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Taking this phone's key line off a computer.</summary>
internal sealed partial class LinkSession
{
    private Computer? _removing;
    private bool _removalStopped;

    /// <summary>
    /// Takes this phone's line off the computer. Only the computer's own word counts: a question, a failure and a call that was stopped all mean "not known to be
    /// gone". A stopped call rests idle like one that worked, so this remembers who closed the link.
    /// </summary>
    /// <param name="computer">Which computer.</param>
    /// <returns>Null when the computer said that the line is gone, else why that isn't known and what to do.</returns>
    internal async Task<string?> RemoveKey(Computer computer)
    {
        await Disconnect(computer.Id).ConfigureAwait(true);
        var link = _links.For(computer);
        if (link.IsError)
        {
            return link.Error.Message;
        }

        (_removing, _removalStopped) = (computer, false);
        try
        {
            var done = await link.Value.RemoveKeyFromComputer(CancellationToken.None).ConfigureAwait(true);
            return _removalStopped ? KeyRemovalText.Stopped : done.Match(state => KeyRemovalText.WhyNot(computer, state), static error => error.Message);
        }
        finally
        {
            _removing = null;
        }
    }

    /// <summary>The person went back while the line was being removed: the call stops. With none running, every link stays as it is.</summary>
    /// <returns>Ends when the call stopped.</returns>
    internal Task StopRemoval() => _removing is { } computer ? Close(computer.Id) : Task.CompletedTask;

    private async Task Close(ComputerId computer)
    {
        _removalStopped |= _removing?.Id == computer;
        _ = await _links.Do(computer, static (link, _) => link.Disconnect(), CancellationToken.None).ConfigureAwait(true);
    }
}
