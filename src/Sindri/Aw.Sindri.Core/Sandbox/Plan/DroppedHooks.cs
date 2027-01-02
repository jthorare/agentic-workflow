using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>
/// Puts <see cref="HookTreatment.Drop"/> into effect (#4650): finds the hook commands in a Claude Code settings file that run a dropped hook,
/// so the settings a sandboxed session reads register none of them.
/// </summary>
public static class DroppedHooks
{
    // Where one shell word ends: blanks and the command separators, so 'a.sh; b.sh' and '(b.sh)' give the word 'b.sh'.
    private static readonly char[] _wordEnds = [' ', '\t', '\n', '\r', ';', '&', '|', '(', ')'];
    private static readonly char[] _quotes = ['"', '\''];

    // Claude Code reads a settings file with comments and trailing commas (#4712), so the filter must too, or such a file gives the Step no hooks at all.
    internal static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>
    /// Whether a settings hook command runs the hook: it holds the tag 'aw:&lt;hook&gt;' as a word, or a word whose file name is '&lt;hook&gt;.sh'.
    /// That covers the bare form, the form an older install wrote inside its cost wrapper ('hook-run.sh aw:&lt;hook&gt; &lt;script&gt;') and a hand-written entry with no tag.
    /// </summary>
    /// <param name="command">The command text of one settings hook entry.</param>
    /// <param name="hook">The hook's name, as <see cref="HookInventory"/> lists it.</param>
    /// <returns>True when the command names the hook.</returns>
    public static bool Names(string command, string hook)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(hook);
        var tag = "aw:" + hook;
        var script = hook + ".sh";
        foreach (var raw in command.Split(_wordEnds, StringSplitOptions.RemoveEmptyEntries))
        {
            var word = raw.Trim(_quotes);
            if (string.Equals(word, tag, StringComparison.Ordinal) || string.Equals(word[(word.LastIndexOf('/') + 1)..], script, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The settings file's text without the hooks a sandboxed session drops: every hook command that names a <see cref="HookTreatment.Drop"/> hook is removed,
    /// then a matcher group left with no command, then an event left with no group. A person's own plain command gets a presence check (<see cref="PersonalHooks"/>).
    /// Nothing else changes its meaning.
    /// </summary>
    /// <param name="settingsJson">The text of a Claude Code 'settings.json' or a Codex 'hooks.json' (the same hooks shape); comments and trailing commas are allowed, and the filtered text has none.</param>
    /// <returns>
    /// The filtered text; the given text itself when nothing in it changes (also when it has no 'hooks' object); null when the text is not JSON,
    /// so the caller never hands an unfiltered file to a session.
    /// </returns>
    public static string? WithoutDroppedHooks(string settingsJson)
    {
        ArgumentNullException.ThrowIfNull(settingsJson);
        try
        {
            var root = JsonNode.Parse(settingsJson, nodeOptions: null, Lenient);
            if (root is not JsonObject settings || settings["hooks"] is not JsonObject events)
            {
                return settingsJson;
            }

            // Both run: the dropped hooks go, then the personal ones that stay get their presence check (#6182).
            var dropped = RemoveFromEvents(events);
            var guarded = PersonalHooks.GuardAll(events);
            return dropped || guarded ? settings.ToJsonString() : settingsJson;
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            return null;   // not JSON, or one object names a property twice (the node model refuses that as an argument error)
        }
    }

    private static bool IsDropped(string command) =>
        HookInventory.Scripts.Any(s => s.Treatment == HookTreatment.Drop && Names(command, s.Name));

    private static bool RemoveFromEvents(JsonObject events)
    {
        var removed = false;
        foreach (var (name, value) in events.ToList())
        {
            if (value is JsonArray groups && RemoveFromGroups(groups))
            {
                removed = true;
                if (groups.Count == 0)
                {
                    _ = events.Remove(name);
                }
            }
        }

        return removed;
    }

    private static bool RemoveFromGroups(JsonArray groups)
    {
        var removed = false;
        for (var i = groups.Count - 1; i >= 0; i--)
        {
            if (groups[i] is JsonObject group && group["hooks"] is JsonArray commands && RemoveCommands(commands))
            {
                removed = true;
                if (commands.Count == 0)
                {
                    groups.RemoveAt(i);
                }
            }
        }

        return removed;
    }

    private static bool RemoveCommands(JsonArray commands)
    {
        var before = commands.Count;
        for (var i = commands.Count - 1; i >= 0; i--)
        {
            if (commands[i] is JsonObject entry && entry["command"] is JsonValue value && value.TryGetValue<string>(out var command) && IsDropped(command))
            {
                commands.RemoveAt(i);
            }
        }

        return commands.Count != before;
    }
}
