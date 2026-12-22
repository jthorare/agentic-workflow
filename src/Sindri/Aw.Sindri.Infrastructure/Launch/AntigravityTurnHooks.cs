using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The turn hooks of an Antigravity skill Step: Antigravity reads named hooks from '&lt;home&gt;/.gemini/config/hooks.json',
/// where PreToolUse and PostToolUse take matcher groups and Stop and PreInvocation take bare handler arrays.
/// PreToolUse prints '{"decision":"allow"}' because agy 1.x treats empty output or '{}' as a tool denial.
/// </summary>
internal static class AntigravityTurnHooks
{
    private static readonly JsonSerializerOptions _write = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The hooks.json content for an Antigravity skill launch, one trailing newline.</summary>
    /// <returns>The UTF-8 JSON bytes.</returns>
    internal static byte[] Render()
    {
        static JsonObject Handler(string command) => new() { ["type"] = "command", ["command"] = command };
        static JsonObject MatcherGroup(string command) => new() { ["matcher"] = "*", ["hooks"] = new JsonArray(Handler(command)) };

        var document = new JsonObject
        {
            ["aw:sindri-turn-hooks"] = new JsonObject
            {
                ["Stop"] = new JsonArray(Handler(TurnHookCommands.Printing(TurnHookCommands.StopWhenFullyIdle, "{}"))),
                ["PreInvocation"] = new JsonArray(Handler(TurnHookCommands.Printing(TurnHookCommands.PromptAfterTurnEnd, "{}"))),
                ["PreToolUse"] = new JsonArray(MatcherGroup(TurnHookCommands.Printing(TurnHookCommands.PreTool, """{"decision":"allow"}"""))),
                ["PostToolUse"] = new JsonArray(MatcherGroup(TurnHookCommands.Printing(TurnHookCommands.PostTool, "{}"))),
            },
        };
        return [.. Encoding.UTF8.GetBytes(document.ToJsonString(_write)), .. "\n"u8];
    }
}
