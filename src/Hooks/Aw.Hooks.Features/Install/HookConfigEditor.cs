using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Hooks.Core.Errors;
using Aw.Hooks.Core.Model;
using Aw.Kernel;

namespace Aw.Hooks.Features.Install;

/// <summary>
/// Puts the toolkit's entries into the text of an agent's hook file. An entry takes the place of the first one of ours on its event, because Codex keys its
/// trust by position; the others of ours go. Nothing of anyone else's moves or changes.
/// </summary>
internal static class HookConfigEditor
{
    private const string Hooks = "hooks";

    /// <summary>The edited text.</summary>
    /// <param name="Text">The whole new text; the given one when nothing changed.</param>
    /// <param name="Changed">Whether the file has to be written.</param>
    /// <param name="Strict">False when the file held comments or trailing commas, which a replaced entry may lose.</param>
    internal sealed record Edit(string Text, bool Changed, bool Strict);

    /// <summary>Edits a configuration.</summary>
    /// <param name="text">The file's text; null or blank for a new one.</param>
    /// <param name="provider">Whose file it is.</param>
    /// <param name="plan">Gives the handlers to register from the ones registered now.</param>
    /// <param name="binary">The dispatcher the entries run.</param>
    /// <returns>The edit, or AW-HOOK-010 when the text isn't one JSON object.</returns>
    internal static Result<Edit> Apply(string? text, ProviderKind provider, Func<IReadOnlySet<string>, IReadOnlySet<string>> plan, string binary)
    {
        var blank = string.IsNullOrWhiteSpace(text);
        var source = blank || text is null ? "{}\n" : text;
        try
        {
            if (JsonNode.Parse(source, documentOptions: JsonText.Lenient) is not JsonObject root || root[Hooks] is not (null or JsonObject))
            {
                return HooksErrors.CorruptProviderConfig.With("not one JSON object with an object of hooks");
            }

            var edited = provider == ProviderKind.Antigravity ? Named(source, root, plan, binary) : ByEvent(source, root, provider, plan, binary);
            var changed = edited != source;
            using var check = JsonDocument.Parse(edited, JsonText.Lenient);   // never hand back a text the agent can't read
            return new Edit(changed || !blank ? edited : "", changed, IsStrict(source));
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            return HooksErrors.CorruptProviderConfig.With("not valid JSON");   // the parser's own message can quote the file
        }
    }

    private static bool IsStrict(string text)
    {
        try
        {
            using var strict = JsonDocument.Parse(text);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string ByEvent(string text, JsonObject root, ProviderKind provider, Func<IReadOnlySet<string>, IReadOnlySet<string>> plan, string binary)
    {
        var flat = provider == ProviderKind.Cursor;
        var events = root[Hooks] as JsonObject ?? [];
        var installed = CommandsUnder(events).SelectMany(static c => OwnedCommands.Handlers(c) ?? []);
        var entries = HookPacks.Entries(provider, plan(installed.ToHashSet(StringComparer.Ordinal)), binary);
        if (flat && entries.Count > 0 && root["version"] is null)
        {
            text = JsonText.Set(text, parent: null, "version", JsonValue.Create(1));
        }

        if (entries.Count > 0 && root.ContainsKey(Hooks) && root[Hooks] is null)
        {
            text = JsonText.Set(text, parent: null, Hooks, new JsonObject());   // 'null' has no place to put an event in
        }

        var names = events.Select(static e => e.Key).Concat(entries.Select(static e => e.Event)).Distinct(StringComparer.Ordinal);
        return names.Where(name => events[name] is null or JsonArray)
            .Aggregate(text, (current, name) => OneEvent(current, name, events[name] as JsonArray ?? [], [.. entries.Where(e => e.Event == name)], flat));
    }

    private static string OneEvent(string text, string name, JsonArray before, IReadOnlyList<HookEntry> entries, bool flat)
    {
        var after = Merge(before, entries, flat);
        if (JsonNode.DeepEquals(before, after))
        {
            return text;
        }

        return after.Count == 0 ? JsonText.Remove(text, Hooks, name) : JsonText.Set(text, Hooks, name, after);
    }

    private static IEnumerable<string> CommandsUnder(JsonObject events) => events.SelectMany(static e => e.Value as JsonArray ?? []).SelectMany(Commands);

    private static JsonArray Merge(JsonArray before, IReadOnlyList<HookEntry> entries, bool flat)
    {
        var after = new JsonArray();
        var placed = false;
        foreach (var item in before)
        {
            var (kept, ours) = Strip(item);
            if (kept is not null)
            {
                after.Add(kept);
            }

            if (ours && !placed)
            {
                Add(after, entries, flat);
                placed = true;
            }
        }

        if (!placed)
        {
            Add(after, entries, flat);
        }

        return after;
    }

    private static void Add(JsonArray list, IReadOnlyList<HookEntry> entries, bool flat)
    {
        foreach (var entry in entries)
        {
            list.Add((JsonNode)(flat ? entry.Handler(flat: true) : entry.Group()));
        }
    }

    // What is left of one list item without our commands (null: nothing), and whether it held one.
    private static (JsonNode? Kept, bool Ours) Strip(JsonNode? item)
    {
        if (!Commands(item).Any(static c => OwnedCommands.Handlers(c) is not null))
        {
            return (item?.DeepClone(), false);
        }

        if (item?.DeepClone() is not JsonObject group || group[Hooks] is not JsonArray commands)
        {
            return (null, true);
        }

        for (var i = commands.Count - 1; i >= 0; i--)
        {
            if (Command(commands[i]) is { } command && OwnedCommands.Handlers(command) is not null)
            {
                commands.RemoveAt(i);
            }
        }

        return (commands.Count == 0 ? null : group, true);
    }

    private static IEnumerable<string> Commands(JsonNode? item) =>
        (item is JsonObject group && group[Hooks] is JsonArray list ? list : Enumerable.Repeat(item, 1)).Select(Command).OfType<string>();

    private static string? Command(JsonNode? entry) =>
        entry is JsonObject handler && handler["command"] is JsonValue value && value.TryGetValue<string>(out var command) ? command : null;

    // Antigravity's file is a map of named hooks, each with its own events.
    private static string Named(string text, JsonObject root, Func<IReadOnlySet<string>, IReadOnlySet<string>> plan, string binary)
    {
        var ours = root.Select(static e => e.Key).Where(static name => OwnedCommands.Named(name) is not null).ToList();
        var installed = ours.SelectMany(static name => OwnedCommands.Named(name) ?? [])
            .Concat(ours.SelectMany(name => CommandsUnder(root[name] as JsonObject ?? [])).SelectMany(static c => OwnedCommands.Handlers(c) ?? []));
        var entries = HookPacks.Entries(ProviderKind.Antigravity, plan(installed.ToHashSet(StringComparer.Ordinal)), binary);
        var hook = new JsonObject();
        foreach (var entry in entries)
        {
            var tools = entry.Event.EndsWith("ToolUse", StringComparison.Ordinal);
            hook[entry.Event] = new JsonArray(tools ? entry.Group(fallbackMatcher: "*") : entry.Handler(flat: false));
        }

        foreach (var name in ours.Where(name => name != HookEntry.NativeId || hook.Count == 0))
        {
            text = JsonText.Remove(text, parent: null, name);
        }

        return hook.Count == 0 || JsonNode.DeepEquals(root[HookEntry.NativeId], hook) ? text : JsonText.Set(text, parent: null, HookEntry.NativeId, hook);
    }
}
