using System.Text.Json;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// What `rex block inspect -s &lt;session&gt; &lt;block&gt; --json` says about a block. Supports both real `rex 1.0.1`
/// payloads (top-level `session_id` + `block.flavor` = `com.superlogical.terminal.*`, `block.placement` = `placed`,
/// `block.window_id`, `block.owner`) and the synthetic test shape (top-level `kind` = `agent` + live `state`).
/// </summary>
/// <param name="Session">The Rex session the block is in.</param>
/// <param name="IsAgent">True when the block is a live interactive terminal or agent block.</param>
/// <param name="IsLive">True when the block is placed/live and not exited, closed, dead or stopped.</param>
/// <param name="Window">Optional `block.window_id` for `session.select`.</param>
/// <param name="Owner">Optional `block.owner` client id (e.g. Rex.app) for `session.select`.</param>
internal sealed record RexBlockFacts(string Session, bool IsAgent, bool IsLive, string? Window = null, string? Owner = null)
{
    private static readonly string[] _ended = ["exited", "closed", "dead", "stopped"];

    /// <summary>True when Sindri may type into the block: a live terminal or agent block. Any other block is a read-only preview.</summary>
    internal bool CanAttach => IsAgent && IsLive;

    /// <summary>Reads the answer; null when it is not a JSON object or has no top-level 'session_id' that passes <see cref="RexBlockId"/>.</summary>
    /// <param name="json">Standard output of `rex block inspect --json`.</param>
    /// <returns>The facts, or null.</returns>
    internal static RexBlockFacts? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? ParseRoot(document.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static RexBlockFacts? ParseRoot(JsonElement root)
    {
        if (Text(root, "session_id") is not { } session || !RexBlockId.IsValid(session))
        {
            return null;
        }

        var (window, owner, realTerminal, realPlaced) = ReadBlock(root);
        var state = Text(root, "state");
        var syntheticAgent = string.Equals(Text(root, "kind"), "agent", StringComparison.Ordinal);
        var syntheticLive = state is { Length: > 0 } && !_ended.Contains(state, StringComparer.Ordinal);
        return syntheticAgent && syntheticLive
            ? new RexBlockFacts(session, IsAgent: true, IsLive: true, window, owner)
            : new RexBlockFacts(session, realTerminal, realPlaced, window, owner);
    }

    private static (string? Window, string? Owner, bool RealTerminal, bool RealPlaced) ReadBlock(JsonElement root)
    {
        if (!root.TryGetProperty("block", out var block) || block.ValueKind != JsonValueKind.Object)
        {
            return (null, null, false, false);
        }

        var flavor = Text(block, "flavor");
        var realTerminal = flavor is { Length: > 0 } && flavor.StartsWith("com.superlogical.terminal", StringComparison.Ordinal);
        var realPlaced = string.Equals(Text(block, "placement"), "placed", StringComparison.Ordinal);
        return (ValidId(Text(block, "window_id")), ValidId(Text(block, "owner")), realTerminal, realPlaced);
    }

    private static string? ValidId(string? value) => value is { Length: > 0 } && RexBlockId.IsValid(value) ? value : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
