using System.Text.Json;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// What `rex block inspect &lt;block&gt; --json` says about a block. Only top-level fields count: a nested one never does. 'session_id' was checked on rex 1.0.2; 'kind' and
/// 'state' are the field names the boards packet (PR 4) implies for "a live agent block" and were not read from a real rex, so they are named here and nowhere else.
/// </summary>
/// <param name="Session">The Rex session the block is in.</param>
/// <param name="IsAgent">True when 'kind' is 'agent'.</param>
/// <param name="IsLive">True when 'state' is present and not one of exited, closed, dead or stopped.</param>
internal sealed record RexBlockFacts(string Session, bool IsAgent, bool IsLive)
{
    private static readonly string[] _ended = ["exited", "closed", "dead", "stopped"];

    /// <summary>True when Sindri may type into the block: a live agent block. Any other block is a read-only preview.</summary>
    internal bool CanAttach => IsAgent && IsLive;

    /// <summary>Reads the answer; null when it is not a JSON object or has no top-level 'session_id' that passes <see cref="RexBlockId"/>.</summary>
    /// <param name="json">Standard output of `rex block inspect --json`.</param>
    /// <returns>The facts, or null.</returns>
    internal static RexBlockFacts? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement is not { ValueKind: JsonValueKind.Object } root || Text(root, "session_id") is not { } session || !RexBlockId.IsValid(session))
            {
                return null;
            }

            var state = Text(root, "state");
            return new RexBlockFacts(
                session,
                string.Equals(Text(root, "kind"), "agent", StringComparison.Ordinal),
                state is { Length: > 0 } && !_ended.Contains(state, StringComparer.Ordinal));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
