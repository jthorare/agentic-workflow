using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Taking this phone's key line off a computer.</summary>
internal sealed partial class LinkSession
{
    private readonly List<Removal> _removals = [];

    /// <summary>
    /// Takes this phone's line off the computer. Only the computer's own word counts: a question, a failure and a call that was stopped all mean "not known to be
    /// gone". A stopped call rests idle like one that worked, so each call remembers whether its own link was closed.
    /// </summary>
    /// <param name="computer">Which computer.</param>
    /// <returns>Null when the computer said that the line is gone, else why that isn't known and what to do.</returns>
    internal async Task<string?> RemoveKey(Computer computer)
    {
        // Register this removal before disconnecting so a draining DisconnectCore excludes this removal while stopping earlier ones.
        var removal = new Removal(computer);
        _removals.Add(removal);
        var disconnecting = DisconnectCore(computer.Id, except: removal);
        try
        {
            await disconnecting.ConfigureAwait(true);
            if (removal.Stopped)
            {
                return KeyRemovalText.Stopped;
            }

            var link = _links.For(computer);
            if (link.IsError)
            {
                return link.Error.Message;
            }

            var done = await link.Value.RemoveKeyFromComputer(CancellationToken.None).ConfigureAwait(true);
            if (removal.Stopped)
            {
                return KeyRemovalText.Stopped;
            }

            var why = done.Match(state => KeyRemovalText.WhyNot(computer, state), static error => error.Message);
            if (why is not null)
            {
                await Close(computer.Id, except: removal).ConfigureAwait(true);   // a link left failed would be dialled by the next change of network
            }

            return why;
        }
        finally
        {
            _ = _removals.Remove(removal);
        }
    }

    /// <summary>Holds a computer's place for a removal that has something to do first. Cancel and a lock of the app stop it, as they stop the removal itself.</summary>
    /// <param name="computer">Which computer.</param>
    /// <returns>The removal; give it to <see cref="EndRemoval"/>.</returns>
    internal Removal BeginRemoval(Computer computer)
    {
        var removal = new Removal(computer);
        _removals.Add(removal);
        return removal;
    }

    /// <summary>That removal's first step is over.</summary>
    /// <param name="removal">What <see cref="BeginRemoval"/> gave.</param>
    internal void EndRemoval(Removal removal) => _ = _removals.Remove(removal);

    /// <summary>The person went back while the line was being removed: the call stops. With none running, every link stays as it is.</summary>
    /// <returns>Ends when the call stopped.</returns>
    internal async Task StopRemoval()
    {
        foreach (var removal in _removals.ToArray())
        {
            await Close(removal.Computer.Id).ConfigureAwait(true);
        }
    }

    private async Task DisconnectCore(ComputerId computer, Removal? except)
    {
        if (_up?.Id == computer)
        {
            _up = null;
        }

        if (_wanted?.Id == computer)
        {
            _wanted = null;
        }

        await Close(computer, except: except).ConfigureAwait(true);
    }

    private async Task Close(ComputerId computer, bool onlyIfInactive = false, Removal? except = null)
    {
        MarkRemovalsStopped(computer, except);

        var drain = BeginDrain(computer);
        try
        {
            await drain.ConfigureAwait(true);
            if (except?.Stopped == true || (onlyIfInactive && (Current?.Id == computer || _up?.Id == computer)))
            {
                return;
            }

            MarkRemovalsStopped(computer, except);
            _ = await _links.Do(computer, static (link, _) => link.Disconnect(), CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            EndDrain(computer);
        }
    }

    private void MarkRemovalsStopped(ComputerId computer, Removal? except)
    {
        foreach (var removal in _removals.Where(r => r.Computer.Id == computer && !ReferenceEquals(r, except)))
        {
            removal.Stopped = true;
        }
    }

    internal sealed class Removal(Computer computer)
    {
        internal Computer Computer { get; } = computer;

        internal bool Stopped { get; set; }
    }
}
