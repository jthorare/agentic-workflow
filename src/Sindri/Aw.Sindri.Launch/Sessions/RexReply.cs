using System.Text.Json;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>The answer to one request on the control socket (<see cref="RexControl"/>).</summary>
/// <param name="Outcome">What became of it.</param>
/// <param name="Payload">What Rex answered, when it did.</param>
internal readonly record struct RexReply(RexOutcome Outcome, JsonElement Payload)
{
    internal static readonly RexReply Refused = new(RexOutcome.Refused, default);
    internal static readonly RexReply Lost = new(RexOutcome.Lost, default);

    internal bool Answered => Outcome == RexOutcome.Answered;
}
