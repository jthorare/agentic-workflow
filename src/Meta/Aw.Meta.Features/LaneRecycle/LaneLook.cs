using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.LaneRecycle;

/// <summary>What a wait for the lane's turn reads and waits with.</summary>
/// <param name="Sessions">The session the lane's Claude runs now, and its status.</param>
/// <param name="Pane">The lane's screen.</param>
/// <param name="Delay">Waits between polls.</param>
/// <param name="Clock">The current time.</param>
internal sealed record LaneLook(ILaneSessions Sessions, PaneSubmitter Pane, IDelay Delay, TimeProvider Clock);
