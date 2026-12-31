using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Context.Http;
using Aw.Sindri.Contracts.Setup.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>A service's last run.</summary>
/// <param name="Slot">The slot it filled.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Code">The error code when it failed.</param>
/// <param name="RanAt">When it was recorded.</param>
/// <param name="Detail">The failure's message, or null (an ok run, or one recorded before the message was kept).</param>
public sealed record LastRun(DateTimeOffset Slot, ServiceOutcome Outcome, string? Code, DateTimeOffset RanAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Detail = null)
{
    /// <inheritdoc />
    public override string ToString() => "LastRun(hidden)";
}
