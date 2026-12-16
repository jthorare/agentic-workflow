namespace Aw.Meta.Core.Idle;

/// <summary>One lane's state at one look.</summary>
/// <param name="Lane">The lane name.</param>
/// <param name="Session">The lane's session name ("team-lane").</param>
/// <param name="State">What the lane is doing.</param>
/// <param name="Activity">The last time the lane did something (its transcript, its last hook, or for an unseen lane its last message); null when unknown.</param>
/// <param name="LaneSend">True for a lane on this box that does not run Claude Code (nudged with lane-send).</param>
internal sealed record IdleReading(string Lane, string Session, IdleState State, DateTimeOffset? Activity = null, bool LaneSend = false);
