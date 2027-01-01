using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

/// <summary>prompt-sort: a note of the judge beside the person's prompt.</summary>
internal sealed partial class HookCall
{
    private const string Helper = "Project helper: aw-commands show ";

    // Text that no person typed.
    private static readonly string[] _notTyped =
    [
        "<", "[Request interrupted", "Another Claude session sent a message", "Base directory for this skill", "Caveat:", "This session is being continued",
    ];

    internal async Task<HookDecision> Sort()
    {
        var prompt = _event.Prompt ?? "";

        // A slash command is a slash word and then a space or the end. An absolute path has a second slash, and is sorted.
        if (string.IsNullOrWhiteSpace(prompt) || Array.Exists(_notTyped, s => prompt.StartsWith(s, StringComparison.Ordinal))
            || Matches(prompt, @"(?m)^\s*/[A-Za-z][A-Za-z0-9:_-]*(\s|$)"))
        {
            return Allow;
        }

        var data = new JsonObject { ["prompt"] = prompt, ["sessionId"] = Sid };
        var catalog = Env("AW_PROMPT_SORT_COMMANDS") == "1" ? await Catalog(prompt).ConfigureAwait(false) : [];
        if (catalog.Count > 0)
        {
            data["commands"] = Purposes(catalog);
        }

        Attach(data, prompt);
        var result = await Judge(["prompt-sort"], data, Budget("AW_PROMPT_SORT_BUDGET_MS", 4000)).ConfigureAwait(false);
        return result.ExitCode == 0 ? Text(WithHelper(Field(Parse(result.Stdout), "context"), catalog)) : Allow;
    }

    // The catalog entries `aw-commands` finds for the prompt. The space keeps a prompt that starts with a dash from being read as a flag.
    private async Task<List<JsonObject>> Catalog(string prompt)
    {
        var found = await Run("aw-commands", ["search", "--json", " " + prompt[..Math.Min(prompt.Length, 4000)]]).ConfigureAwait(false);
        return found.ExitCode == 0 && Parse("{\"rows\":" + found.Stdout + "}")?["rows"] is JsonArray rows ? [.. rows.OfType<JsonObject>()] : [];
    }

    private static JsonObject Purposes(List<JsonObject> catalog)
    {
        var purposes = new JsonObject();
        foreach (var entry in catalog)
        {
            _ = purposes.TryAdd(Field(entry, "id"), Field(entry, "purpose"));
        }

        return purposes;
    }

    // The judge's last line can name one entry: how to run that one goes below it.
    private static string WithHelper(string context, List<JsonObject> catalog)
    {
        var last = context[(context.LastIndexOf('\n') + 1)..];
        if (!last.StartsWith(Helper, StringComparison.Ordinal) || catalog.Find(e => Field(e, "id") == last[Helper.Length..]) is not { } entry)
        {
            return context;
        }

        var shown = new JsonObject { ["id"] = entry["id"]?.DeepClone(), ["run"] = entry["run"]?.DeepClone(), ["effects"] = entry["effects"]?.DeepClone() };
        var text = shown.ToJsonString();
        return text.Length <= 1200 ? string.Create(CultureInfo.InvariantCulture, $"{context}\nCatalog entry: {text}") : context;
    }
}
