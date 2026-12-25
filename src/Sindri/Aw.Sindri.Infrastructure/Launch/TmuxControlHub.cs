using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// One control client for each session somebody views. It attaches at the first view, is shared by every viewer and stays after the last one
/// (ten minutes; one for a session Sindri did not start), so the user's attach hooks run once per viewed session and not per view. A client that is lost or can't attach (tmux older than 3.2) is
/// tried again after a pause that grows to a minute; its viewers, and sessions over the cap, spawn tmux for each call.
/// </summary>
internal sealed class TmuxControlHub(TmuxHostOptions options, TimeProvider time, Action<string>? warn, int cap) : IDisposable
{
    private static readonly TimeSpan _linger = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _foreignLinger = TimeSpan.FromMinutes(1);   // tmux attach prefers a session nobody is on, so the user's own are let go soon
    private static readonly TimeSpan _attachBudget = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _firstPause = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _longestPause = TimeSpan.FromMinutes(1);
    private readonly Lock _gate = new();
    private readonly Dictionary<(string Socket, bool IsPath, string Session), Viewed> _viewed = [];
    private bool _stopped;
    private int _warned;

    /// <summary>A viewer's share of its session's client.</summary>
    /// <param name="target">The pane to watch.</param>
    /// <param name="wake">Told when the pane wrote something, and when the client is gone.</param>
    /// <returns>The share.</returns>
    public TmuxControlLease Join(TerminalTarget target, Action wake)
    {
        var lease = new TmuxControlLease(this, target, wake);
        lock (_gate)
        {
            if (!_viewed.TryGetValue(lease.Key, out var viewed))
            {
                _viewed[lease.Key] = viewed = new Viewed { Linger = target.Foreign ? _foreignLinger : _linger };
            }

            viewed.Leases.Add(lease);
            viewed.Unwatched?.Dispose();
            viewed.Unwatched = null;
        }

        _ = Current(target);
        return lease;
    }

    public void Leave(TmuxControlLease lease)
    {
        lock (_gate)
        {
            if (_viewed.TryGetValue(lease.Key, out var viewed) && viewed.Leases.Remove(lease) && viewed.Leases.Count == 0)
            {
                viewed.Unwatched = time.CreateTimer(_ => Drop(lease.Key, viewed), state: null, viewed.Linger, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>The session's client, attached anew when there is none, the pause since the last try is over and the cap has room.</summary>
    /// <param name="target">The viewer's pane.</param>
    /// <returns>The client, attached or not yet, or null.</returns>
    public Attachment? Current(TerminalTarget target)
    {
        lock (_gate)
        {
            if (_stopped || !_viewed.TryGetValue((target.Socket, target.SocketIsPath, target.Session), out var viewed))
            {
                return null;
            }

            if (viewed.Attachment is { Client.Closed: false } live)
            {
                return live;
            }

            if (Waits(viewed))
            {
                return viewed.Attachment;
            }

            // one that stayed up for a minute was healthy: its loss starts the pauses again
            var healthy = viewed.Attachment is { UpAt: { } up } last && time.GetElapsedTime(up, last.LostAt ?? time.GetTimestamp()) >= _longestPause;
            var doubled = viewed.Pause + viewed.Pause;
            viewed.Pause = viewed.Pause == TimeSpan.Zero || healthy ? _firstPause : doubled < _longestPause ? doubled : _longestPause;
            viewed.TriedAt = time.GetTimestamp();
            return viewed.Attachment = Start(target);
        }
    }

    // Too soon after the last try, or as many clients as may run already do.
    private bool Waits(Viewed viewed) =>
        (viewed.Pause > TimeSpan.Zero && time.GetElapsedTime(viewed.TriedAt) < viewed.Pause)
        || (_viewed.Values.Where(static v => v.Attachment is { Client.Closed: false }).Take(cap).Count() >= cap && !EndAnUnwatched());

    // A client nobody views gives its place to a session somebody opens.
    private bool EndAnUnwatched()
    {
        foreach (var (key, viewed) in _viewed)
        {
            if (viewed is { Leases.Count: 0, Attachment: { Client.Closed: false } attachment })
            {
                viewed.Unwatched?.Dispose();
                _ = _viewed.Remove(key);
                attachment.End();
                return true;
            }
        }

        return false;
    }

    /// <summary>Ends every client's process: Sindri is stopping.</summary>
    public void Dispose()
    {
        Viewed[] all;
        lock (_gate)
        {
            _stopped = true;
            all = [.. _viewed.Values];
            _viewed.Clear();
        }

        foreach (var viewed in all)
        {
            viewed.Unwatched?.Dispose();
            viewed.Attachment?.End();
        }
    }

    private void Drop((string Socket, bool IsPath, string Session) key, Viewed viewed)
    {
        lock (_gate)
        {
            if (viewed.Leases.Count > 0 || !_viewed.TryGetValue(key, out var held) || !ReferenceEquals(held, viewed))
            {
                return;
            }

            _ = _viewed.Remove(key);
            viewed.Unwatched?.Dispose();
        }

        viewed.Attachment?.End();
    }

    private Attachment? Start(TerminalTarget target)
    {
        var args = TmuxControlCommand.Attach(target.Session);
        if (TmuxAllowlist.Check(target.Foreign ? TmuxList.Foreign : TmuxList.Launch, args).IsError)
        {
            return null;
        }

        var socket = target.SocketIsPath ? new[] { "-S", target.Socket } : ["-L", target.Socket];
        var extra = options.TmuxTmpDir is { } tmp ? new Dictionary<string, string?>(StringComparer.Ordinal) { ["TMUX_TMPDIR"] = tmp } : null;
        var start = ChildEnvironment.Start(options.Executable, [.. socket, .. args], extra);
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        _ = start.Environment.Remove("TMUX");   // a pane's own server is never ours
        _ = start.Environment.Remove("TMUX_PANE");
        try
        {
            var process = Process.Start(start);
            if (process is not null)
            {
                OwnTmuxClients.Add(process.Id);   // before it can show up in 'list-clients'
            }

            return process is null ? null : Watch(process, (target.Socket, target.SocketIsPath, target.Session), target);
        }
        catch (Win32Exception)
        {
            return null;   // no tmux: the spawned calls say so
        }
    }

    private Attachment Watch(Process process, (string Socket, bool IsPath, string Session) key, TerminalTarget viewed)
    {
#pragma warning disable CA2000 // the client ends with its process (Kill, then its read loop closes it); nothing else in it needs a dispose
        var client = new TmuxControlClient(process.StandardOutput.BaseStream, process.StandardInput.BaseStream, () => Kill(process), pane => Tell(key, pane), time);
        var attachment = new Attachment(process, client);
#pragma warning restore CA2000
        attachment.Attached = Report(attachment, process, viewed);
        _ = Finish(attachment, process, key);
        return attachment;
    }

    private void Tell((string Socket, bool IsPath, string Session) key, string? pane)
    {
        TmuxControlLease[] told;
        lock (_gate)
        {
            told = _viewed.TryGetValue(key, out var viewed) ? [.. viewed.Leases.Where(l => pane is null || string.Equals(l.PaneId, pane, StringComparison.Ordinal))] : [];
        }

        foreach (var lease in told)
        {
            lease.Wake();
        }
    }

    // A tmux that refused the attach says why on stderr; a client Sindri killed says nothing.
    private async Task<bool> Report(Attachment attachment, Process process, TerminalTarget viewed)
    {
        var errors = process.StandardError.ReadToEndAsync();
        bool attached;
        try
        {
            attached = await attachment.Client.Ready.WaitAsync(_attachBudget, time).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            attachment.End();   // it would hold one of the places without ever being used
            attached = await attachment.Client.Ready.ConfigureAwait(false);
        }
        if (attached)
        {
            attachment.ServerPid = await ServerOf(attachment.Client, viewed).ConfigureAwait(false);
        }

        attachment.UpAt = attached ? time.GetTimestamp() : null;
        if (!attached)
        {
            var why = (await errors.ConfigureAwait(false)).Trim();
            if (why.Length > 0 && Interlocked.Exchange(ref _warned, 1) == 0)
            {
                warn?.Invoke("tmux control mode did not attach, so the terminal view polls (it needs tmux 3.2 or newer): " + why.Split('\n')[0]);
            }
        }

        return attached;
    }

    // Asked once, of the client itself: it keeps its server while it lives. 0 (no clear answer) matches no pane's server.
    private static async Task<int> ServerOf(TmuxControlClient client, TerminalTarget viewed)
    {
        if (TmuxControlLine.From(viewed.Foreign ? TmuxList.Foreign : TmuxList.Launch, ["display-message", "-p", "-t", viewed.Pane, "#{pid}"]) is not { } line)
        {
            return 0;
        }

        var answer = await client.Run([line], CancellationToken.None).ConfigureAwait(false);
        return answer is { Ok: true, Replies: [{ Lines: [var text] }] } && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) ? pid : 0;
    }

    private async Task Finish(Attachment attachment, Process process, (string Socket, bool IsPath, string Session) key)
    {
        await attachment.Client.Ended.ConfigureAwait(false);
        attachment.LostAt = time.GetTimestamp();
        Tell(key, pane: null);
        _ = await attachment.Attached.ConfigureAwait(false);
        await process.WaitForExitAsync().ConfigureAwait(false);
        OwnTmuxClients.Remove(process.Id);
        process.Dispose();
    }

    private sealed class Viewed
    {
        public required TimeSpan Linger { get; init; }

        public List<TmuxControlLease> Leases { get; } = [];

        public Attachment? Attachment { get; set; }

        public long TriedAt { get; set; }

        public TimeSpan Pause { get; set; }

        public ITimer? Unwatched { get; set; }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (InvalidOperationException)
        {
            // it already ended
        }
    }

    /// <summary>One client process and what reads it.</summary>
    internal sealed class Attachment(Process process, TmuxControlClient client)
    {
        public TmuxControlClient Client { get; } = client;

        public Task<bool> Attached { get; set; } = Task.FromResult(false);

        /// <summary>Gets or sets the pid of the server the client attached to; 0 when it did not say.</summary>
        public int ServerPid { get; set; }

        /// <summary>Gets or sets when tmux took the attach, or null while it has not.</summary>
        public long? UpAt { get; set; }

        /// <summary>Gets or sets when the client was gone, or null while it lives.</summary>
        public long? LostAt { get; set; }

        /// <summary>Gets a value indicating whether tmux took the attach.</summary>
        public bool Up => UpAt is not null;

        public void End() => Kill(process);
    }
}
