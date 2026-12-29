using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The turn hooks of an Antigravity launch (skill Step or attended card/resume launch): Antigravity reads named hooks from '&lt;home&gt;/.gemini/config/hooks.json'
/// or a plugin's 'hooks.json', where PreToolUse and PostToolUse take matcher groups and SessionStart, Stop and PreInvocation take bare handler arrays.
/// PreToolUse prints '{"decision":"allow"}' because agy 1.x treats empty output or '{}' as a tool denial.
/// </summary>
internal static class AntigravityTurnHooks
{
    private static readonly JsonSerializerOptions _write = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The hooks.json content for an Antigravity turn-reporting launch, one trailing newline.</summary>
    /// <param name="resume">True for an attended resume, whose SessionStart also marks the ended turn so waiting messages deliver once the prompt opens.</param>
    /// <returns>The UTF-8 JSON bytes.</returns>
    internal static byte[] Render(bool resume = false)
    {
        var sessionStart = resume
            ? new JsonArray(Handler(TurnHookCommands.Printing(TurnHookCommands.Resumed, "{}")), Handler(TurnHookCommands.Printing(TurnHookCommands.Started, "{}")))
            : new JsonArray(Handler(TurnHookCommands.Printing(TurnHookCommands.Started, "{}")));

        var document = new JsonObject
        {
            ["aw:sindri-turn-hooks"] = new JsonObject
            {
                ["SessionStart"] = sessionStart,
                ["Stop"] = new JsonArray(Handler(TurnHookCommands.Printing(TurnHookCommands.StopWhenFullyIdle, "{}"))),
                ["PreInvocation"] = new JsonArray(Handler(TurnHookCommands.PromptAfterTurnEnd)),
                ["PreToolUse"] = new JsonArray(MatcherGroup(TurnHookCommands.Printing(TurnHookCommands.PreTool, """{"decision":"allow"}"""))),
                ["PostToolUse"] = new JsonArray(MatcherGroup(TurnHookCommands.Printing(TurnHookCommands.PostTool, "{}"))),
            },
        };
        return Serialize(document);
    }

    /// <summary>The hooks.json content for a fresh attended Antigravity open without opening text: start hook only.</summary>
    /// <returns>The UTF-8 JSON bytes.</returns>
    internal static byte[] RenderStart()
    {
        var document = new JsonObject
        {
            ["aw:sindri-turn-hooks"] = new JsonObject
            {
                ["SessionStart"] = new JsonArray(Handler(TurnHookCommands.Printing(TurnHookCommands.Started, "{}"))),
            },
        };
        return Serialize(document);
    }

    private static JsonObject Handler(string command) => new() { ["type"] = "command", ["command"] = command };

    private static JsonObject MatcherGroup(string command) => new() { ["matcher"] = "*", ["hooks"] = new JsonArray(Handler(command)) };

    private static byte[] Serialize(JsonObject document) => [.. Encoding.UTF8.GetBytes(document.ToJsonString(_write)), .. "\n"u8];
}
