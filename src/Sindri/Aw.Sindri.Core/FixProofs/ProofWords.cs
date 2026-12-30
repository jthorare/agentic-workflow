using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>A check in plain words, so that a person sees what a verdict stands on. The words come from the script alone; what this can't put into words is shown as it is written.</summary>
public static class ProofWords
{
    private const int MaxValue = 200;

    /// <summary>Puts a check into words.</summary>
    /// <param name="script">The script; <see cref="ProofScript.Problem(string?)"/> found nothing wrong with it.</param>
    /// <returns>Where it runs, then a line per step: what it does and what it expects.</returns>
    public static IReadOnlyList<string> Of(string script)
    {
        using var document = JsonDocument.Parse(script);
        var root = document.RootElement;
        List<string> lines = [];
        if (Items(root, "viewports") is { Count: > 0 } windows)
        {
            lines.Add("Window: " + string.Join(", ", windows.Select(static w => Clean(w.ToString()))));
        }

        if (root.TryGetProperty("localStorage", out var stored) && stored.ValueKind == JsonValueKind.Object && stored.EnumerateObject().Any())
        {
            lines.Add("Stored in the browser first: " + string.Join(", ", stored.EnumerateObject().Select(static p => Clean(p.Name) + " = " + Quoted(p.Value.ToString()))));
        }

        lines.AddRange(Items(root, "steps").Select(static (s, i) => string.Create(CultureInfo.InvariantCulture, $"{i + 1}. {Does(s)}. Expects {Expects(s)}.")));
        return lines;
    }

    private static string Does(JsonElement step)
    {
        var target = Text(step, "target");
        return Text(step, "action") switch
        {
            "goto" => "Open " + Clean(target),
            "click" => "Click " + Target(step, "target"),
            "fill" => $"Type {Quoted(Text(step, "value"))} into {Target(step, "target")}",
            "expect-visible" => "Look for the text " + Quoted(target),
            "scroll" => $"Scroll {Target(step, "target")} to {Clean(Text(step, "value") is { Length: > 0 } place ? place : "end")}",
            "drag" => $"Drag {Target(step, "target")} onto {Target(step, "to")}{(step.TryGetProperty("holdAlt", out var alt) && alt.ValueKind == JsonValueKind.True ? " with Alt held" : string.Empty)}",
            "press" => "Press " + Clean(Text(step, "key")) + (target.Length > 0 ? " in " + Target(step, "target") : string.Empty),
            _ => Clean(step.GetRawText()),
        };
    }

    private static string Expects(JsonElement step)
    {
        if (!step.TryGetProperty("expectedState", out var state) || state.ValueKind != JsonValueKind.Object)
        {
            return "nothing";
        }

        return Text(state, "kind") switch
        {
            "text-visible" => $"the text {Quoted(Text(state, "text"))} to show",
            "text-absent" => $"the text {Quoted(Text(state, "text"))} not to show",
            "testid-visible" => $"the element {Quoted(Text(state, "testId"))} to show",
            "testid-absent" => $"the element {Quoted(Text(state, "testId"))} not to show",
            "url-path" => "the address to be " + Clean(Text(state, "path")),
            "url-search" => $"the address to have {Clean(Text(state, "param"))}={Clean(Text(state, "value"))}",
            "input-value" => $"the field {Quoted(Text(state, "testId"))} to hold {Quoted(Text(state, "value"))}",
            _ => Clean(state.GetRawText()),
        };
    }

    // 'role:button|Save', 'text:Save' or a test id, as ui-evidence reads them; 'index' counts from 0
    private static string Target(JsonElement step, string name)
    {
        var target = Text(step, name);
        var bar = target.IndexOf('|', StringComparison.Ordinal);
        var words = target.StartsWith("role:", StringComparison.Ordinal) && bar > 0 ? $"the {Clean(target[5..bar])} {Quoted(target[(bar + 1)..])}"
            : target.StartsWith("text:", StringComparison.Ordinal) ? "the text " + Quoted(target[5..])
            : "the element " + Quoted(target);
        return step.TryGetProperty("index", out var index) && index.ValueKind == JsonValueKind.Number && index.TryGetInt32(out var nth) ? string.Create(CultureInfo.InvariantCulture, $"{words} (number {nth + 1})") : words;
    }

    private static string Quoted(string value) => "\"" + Clean(value) + "\"";

    // why the count: a value cut without a word could hide what the check really asks for
    private static string Clean(string value)
    {
        var text = new StringBuilder();
        foreach (var rune in value.EnumerateRunes())
        {
            var kind = Rune.GetUnicodeCategory(rune);
            _ = kind == UnicodeCategory.Format ? text : kind is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ? text.Append(' ') : text.Append(rune);
        }

        return text.Length <= MaxValue ? text.ToString() : string.Create(CultureInfo.InvariantCulture, $"{text.ToString(0, MaxValue)}… ({text.Length - MaxValue} more characters)");
    }

    private static string Text(JsonElement owner, string name) => owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;   // why: a string is never null

    private static List<JsonElement> Items(JsonElement owner, string name) => owner.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray()] : [];
}
