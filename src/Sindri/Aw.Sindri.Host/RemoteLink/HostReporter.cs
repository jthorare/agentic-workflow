using System.Globalization;
using System.Threading.Channels;
using Aw.RemoteLink.Core;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>
/// Turns what the link tells into the host's entry, its control record and the lines the person reads. One reader takes the news in order, so a record of an old
/// tunnel can't be written after the new one. The link's calls only put news in a queue and go on.
/// </summary>
internal sealed class HostReporter(HostRecord record, ITunnelWatcher watcher, TimeProvider clock) : ILinkObserver
{
    private readonly Channel<HostNews> _news = Channel.CreateUnbounded<HostNews>(new UnboundedChannelOptions { SingleReader = true });
    private volatile TaskCompletionSource<LinkState> _failed = Waiting();
    private TunnelStatus? _told;
    private HostNews? _who;
    private int? _port;
    private bool _saidStarting;

    /// <summary>Gets where the HTTP calls put who answered.</summary>
    internal ChannelWriter<HostNews> News => _news.Writer;

    /// <summary>Gets a task that completes when the link fails, or already did. A link that came up again after a failure gives a new task.</summary>
    internal Task<LinkState> Failed => _failed.Task;

    // The link calls this under its own lock, in order, so the task and the queue never disagree about what came last.
    public void Changed(ComputerId computer, LinkState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Phase == LinkPhase.Failed)
        {
            _ = _failed.TrySetResult(state);
        }
        else if (_failed.Task.IsCompleted)
        {
            _failed = Waiting();
        }

        _ = _news.Writer.TryWrite(new HostNews(state));
    }

    /// <summary>Reads the news until <see cref="Close"/>.</summary>
    internal async Task Run()
    {
        await foreach (var next in _news.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
        {
            if (next.Who is not null)
            {
                _who = next;
                Publish();
            }
            else if (next.State is { } state)
            {
                await Take(state).ConfigureAwait(false);
            }
        }
    }

    internal void Close() => _ = _news.Writer.TryComplete();

    /// <summary>Writes the entry and tells the watcher, once per change.</summary>
    internal async ValueTask Tell(TunnelPhase phase, int? port = null, string? code = null, string? reason = null)
    {
        var status = new TunnelStatus(record.Host.Value, phase, port, code, reason);
        if (status == _told)
        {
            return;
        }

        _told = status;
        _ = record.Change(entry => entry with { Phase = phase, LocalPort = port ?? entry.LocalPort, Code = code, Reason = reason, ChangedAt = clock.GetUtcNow() });
        await watcher.Tell(status, CancellationToken.None).ConfigureAwait(false);
    }

    private ValueTask Take(LinkState state)
    {
        _port = state.Phase == LinkPhase.Connected ? state.LocalPort : null;
        Publish();
        if (_port is { } port)
        {
            return Tell(TunnelPhase.Connected, port);
        }

        if (state.Phase == LinkPhase.Reconnecting)
        {
            return Tell(TunnelPhase.Reconnecting, port: null, SindriErrors.TunnelFailed.Code, state.Detail ?? "the tunnel dropped");
        }

        // once a run: the watcher hears why the connect takes long. The entry stays 'connecting'
        if (state.IsSindriStarting && !_saidStarting)
        {
            _saidStarting = true;
            return watcher.Tell(new TunnelStatus(record.Host.Value, TunnelPhase.Connecting, LocalPort: null, Code: null, Reason: null) { SindriStarting = true }, CancellationToken.None);
        }

        // The connect itself writes the end, with the fix, and it answers the first host key.
        return state.Phase is LinkPhase.Failed or LinkPhase.Idle or LinkPhase.CheckingHostKey ? ValueTask.CompletedTask : Tell(TunnelPhase.Connecting);
    }

    private static TaskCompletionSource<LinkState> Waiting() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The record is there only while the tunnel works, and it names the Sindri that answered through this very port.
    private void Publish() => _ = record.Store.Publish(record.Host, _port is { } port && _who is { Who: { } who } heard && heard.Port == port
        ? new ControlEndpoint(new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}")), (int)who.Pid, who.Epoch)
        : null);
}
