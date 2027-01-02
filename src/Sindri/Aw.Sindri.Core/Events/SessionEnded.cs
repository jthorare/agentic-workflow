using System.Text.Json.Serialization;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>The 'session.ended' payload (API spec §8.1; sandbox spec §6, §8): the session's end, with its final token usage when the target's reader could tell. Key 'session.ended:&lt;launch&gt;'.</summary>
/// <param name="Launch">The launch.</param>
/// <param name="Reason">Exit, lost or limit.</param>
/// <param name="ExitCode">The agent's exit code for <see cref="SessionEndReason.Exit"/>, otherwise null.</param>
/// <param name="InputTokens">Input tokens in all, or null when the reader had none.</param>
/// <param name="OutputTokens">Output tokens in all, or null when the reader had none.</param>
/// <param name="Kind">Which limit ended the session, for <see cref="SessionEndReason.Limit"/>; left out otherwise.</param>
/// <param name="Limit">The limit's value (bytes for memory, seconds for wall); left out unless the reason is limit.</param>
/// <param name="Peak">The peak of that limit, in the same unit; left out unless the reason is limit.</param>
/// <param name="Terminal">The last lines of the terminal when the agent failed: outside text, scrubbed of secrets and control bytes; left out when none was read (issue 6168).</param>
/// <param name="Peaks">The peaks of every limit, so the limits are tuned from data; left out when the session had no sandbox.</param>
public sealed record SessionEnded(
    [property: JsonPropertyName("launchId")] LaunchId Launch,
    SessionEndReason Reason,
    int? ExitCode,
    long? InputTokens = null,
    long? OutputTokens = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LimitKind? Kind = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Limit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Peak = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LimitPeaks? Peaks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Terminal = null)
{
    /// <summary>True when the session ended because its terminal was closed under it, and not by Sindri's own stop (issue 7063); left out otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TerminalClosed { get; init; }

    /// <summary>A session a sandbox limit ended: the reason is <see cref="SessionEndReason.Limit"/> and the limit's fields are all present.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="end">Which limit, its value and peak.</param>
    /// <returns>The payload.</returns>
    public static SessionEnded Limited(LaunchId launch, LimitEnd end)
    {
        ArgumentNullException.ThrowIfNull(end);
        return new SessionEnded(launch, SessionEndReason.Limit, ExitCode: null, Kind: end.Kind, Limit: end.Limit, Peak: end.Peak, Peaks: end.Peaks);
    }
}
