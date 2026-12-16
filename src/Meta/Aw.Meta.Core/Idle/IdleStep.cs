using Aw.Meta.Core.Obligations;

namespace Aw.Meta.Core.Idle;

/// <summary>What one look at the lanes yields.</summary>
/// <param name="Lines">The watch lines to print.</param>
/// <param name="Memory">The clocks afterwards.</param>
/// <param name="Opened">The nudges this look opened.</param>
/// <param name="Settled">The lanes whose open nudge is settled because they did something.</param>
/// <param name="Escalations">The lanes to put in the owner queue.</param>
internal sealed record IdleStep(IReadOnlyList<string> Lines, IdleMemory Memory, IReadOnlyList<IdleNudge> Opened, IReadOnlyList<string> Settled, IReadOnlyList<IdleEscalation> Escalations);
