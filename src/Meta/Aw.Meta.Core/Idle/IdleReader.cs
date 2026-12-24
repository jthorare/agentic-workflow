using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Ports;
using Aw.Meta.Core.Usage;

namespace Aw.Meta.Core.Idle;

/// <summary>
/// Looks at each lane with an idle limit (the meta lane never): a Claude lane by its pane (an empty prompt), its sessions record (no turn
/// running) and its transcript's last write, a lane running another CLI by its last hook beat, and a remote lane by the session listing,
/// or by its last message when the listing doesn't hold it.
/// </summary>
/// <param name="files">The lane records (which CLI a lane runs).</param>
/// <param name="sessions">What each Claude lane is doing now.</param>
/// <param name="transcripts">Claude Code's transcripts.</param>
/// <param name="pane">The lanes' tmux sessions.</param>
/// <param name="directory">The Claude sessions running on this box, with their busy or idle status.</param>
/// <param name="messages">The inbound messages, for a remote lane's last message.</param>
/// <param name="beats">The hook beats of the lanes that run another CLI.</param>
public sealed class IdleReader(ILaneFiles files, ILaneSessions sessions, IClaudeTranscripts transcripts, ILanePane pane, ISessionDirectory directory, IMessageStore messages, LaneBeats beats)
{
    // Only the transcript's write time is wanted; the tail itself is not read.
    private const int TailBytes = 1024;

    private IReadOnlyList<LiveSession>? _live;

    /// <summary>Reads every lane whose limit is not off.</summary>
    /// <param name="team">The team.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>One reading per checked lane; a lane that can't be read is Unknown.</returns>
    internal async ValueTask<IReadOnlyList<IdleReading>> Read(TeamConfig team, CancellationToken cancellationToken)
    {
        _live = null;
        var rows = new List<IdleReading>();
        foreach (var lane in MissingLanes.Wanted(team).Where(l => team.Idle.Limit(l) is not null))
        {
            var session = team.Team + "-" + lane;
            rows.Add(team.Idle.IsRemote(lane)
                ? await Remote(lane, session, cancellationToken).ConfigureAwait(false)
                : await Local(lane, session, cancellationToken).ConfigureAwait(false));
        }

        return rows;
    }

    private async ValueTask<IdleReading> Local(string lane, string session, CancellationToken cancellationToken)
    {
        var record = await files.Record(lane, cancellationToken).ConfigureAwait(false);
        if (record.IsError)
        {
            return new IdleReading(lane, session, IdleState.Unknown);
        }

        return record.Value is { IsNonClaude: true }
            ? await Beat(lane, session, cancellationToken).ConfigureAwait(false)
            : await Claude(lane, session, record.Value?.Session, cancellationToken).ConfigureAwait(false);
    }

    // A lane running another CLI: its last hook says whether a turn ended (the stop) or runs (a prompt or a tool call).
    private async ValueTask<IdleReading> Beat(string lane, string session, CancellationToken cancellationToken)
    {
        var beat = await beats.Last(lane, cancellationToken).ConfigureAwait(false);
        return beat.IsError || beat.Value is not { } last
            ? new IdleReading(lane, session, IdleState.Unknown, LaneSend: true)
            : new IdleReading(lane, session, last.Stopped ? IdleState.Idle : IdleState.Busy, last.At, LaneSend: true);
    }

    private async ValueTask<IdleReading> Claude(string lane, string session, Ids.SessionId? recorded, CancellationToken cancellationToken)
    {
        var probe = await pane.Probe(session, cancellationToken).ConfigureAwait(false);
        if (probe.IsError || probe.Value is null)
        {
            return new IdleReading(lane, session, IdleState.Unknown);
        }

        var capture = await pane.Capture(session, cancellationToken).ConfigureAwait(false);
        if (capture.IsError)
        {
            return new IdleReading(lane, session, IdleState.Unknown);
        }

        var turn = LaneClaude.Turn(await sessions.Read(session, cancellationToken).ConfigureAwait(false));
        if (turn == LaneTurnState.Unreadable)
        {
            return new IdleReading(lane, session, IdleState.Unknown);
        }

        return UsagePane.AtEmptyPrompt(capture.Value, turn)
            ? new IdleReading(lane, session, IdleState.Idle, await LastWrite(session, recorded, cancellationToken).ConfigureAwait(false))
            : new IdleReading(lane, session, IdleState.Busy);
    }

    // When the lane's transcript was last written; null when it can't be found or read.
    private async ValueTask<DateTimeOffset?> LastWrite(string session, Ids.SessionId? recorded, CancellationToken cancellationToken)
    {
        var id = (await Session(session, cancellationToken).ConfigureAwait(false))?.Session ?? recorded;
        var tail = id is { } found ? await transcripts.Tail(found, TailBytes, cancellationToken).ConfigureAwait(false) : null;
        return tail is { IsSuccess: true, Value: { } read } ? read.ModifiedAt : null;
    }

    // A remote lane: the listing's status when it holds the session, else only its last message is known.
    private async ValueTask<IdleReading> Remote(string lane, string session, CancellationToken cancellationToken)
    {
        if (await Session(session, cancellationToken).ConfigureAwait(false) is { Status.Length: > 0 } live)
        {
            return new IdleReading(lane, session, string.Equals(live.Status, "idle", StringComparison.OrdinalIgnoreCase) ? IdleState.Idle : IdleState.Busy);
        }

        var inbound = await messages.Messages(cancellationToken).ConfigureAwait(false);
        var last = inbound.IsError ? null : inbound.Value.Where(m => m.IsFromLane(session, address: null, StringComparison.OrdinalIgnoreCase)).Max(static m => (DateTimeOffset?)m.At);
        return new IdleReading(lane, session, IdleState.Unseen, last);
    }

    private async ValueTask<LiveSession?> Session(string name, CancellationToken cancellationToken)
    {
        if (_live is null)
        {
            var live = await directory.Live(cancellationToken).ConfigureAwait(false);
            _live = live.IsSuccess ? live.Value : [];
        }

        return _live.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
