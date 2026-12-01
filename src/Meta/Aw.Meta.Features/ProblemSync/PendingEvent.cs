using Aw.Meta.Core.Events;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>One event the diff produced, kept in the row until a run has appended it: the kind, the time and the fields JSON exactly as the diff built them.</summary>
/// <param name="Kind">The event kind, such as problem.opened.</param>
/// <param name="At">When the diff made it.</param>
/// <param name="Fields">The event's fields as one JSON object.</param>
internal sealed record PendingEvent(string Kind, DateTimeOffset At, string Fields)
{
    internal static PendingEvent Of(MetaEvent e) => new(e.Kind, e.At, e.Fields);

    internal MetaEvent ToEvent() => new(0, At, Kind, Lane: null, Fields);
}
