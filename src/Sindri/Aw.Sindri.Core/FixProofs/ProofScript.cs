using System.Text.Json;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>What a check may hold. ui-evidence checks its whole shape; this looks only at what a proof needs.</summary>
public static class ProofScript
{
    /// <summary>The longest check, in characters.</summary>
    public const int MaxLength = 64 * 1024;

    /// <summary>What keeps <paramref name="script"/> from being a check.</summary>
    /// <param name="script">A ui-evidence run script.</param>
    /// <returns>The problem in one sentence, or null.</returns>
    public static string? Problem(string? script)
    {
        if (script is { Length: > MaxLength })
        {
            return "the check is longer than 64 KB";
        }

        try
        {
            using var document = JsonDocument.Parse(script ?? string.Empty);
            return document.RootElement.ValueKind == JsonValueKind.Object ? Problem(document.RootElement) : "the check is not a JSON object";
        }
        catch (JsonException)
        {
            return "the check is not a JSON object";
        }
    }

    private static string? Problem(JsonElement root)
    {
        // why: two readers may keep a different one of two equal keys
        if (root.EnumerateObject().GroupBy(static p => p.Name, StringComparer.Ordinal).Any(static g => g.Skip(1).Any()))
        {
            return "the check names a key twice";
        }

        // why: a sign-in names variables of Sindri's own environment, and the page that gets their values belongs to the commit under test
        if (root.TryGetProperty("login", out var login) && login.ValueKind != JsonValueKind.Null)
        {
            return "a check can't sign in";
        }

        var actions = root.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array ? steps.EnumerateArray().Select(Action).ToList() : [];
        return actions is not ["goto", ..] ? "the first step has to be a goto, which shows that the page is there"
            : actions.TrueForAll(static a => string.Equals(a, "goto", StringComparison.Ordinal)) ? "a step after the goto has to show the fault: a goto that misses its page says nothing"
            : null;
    }

    private static string? Action(JsonElement step) =>
        step.ValueKind == JsonValueKind.Object && step.TryGetProperty("action", out var action) && action.ValueKind == JsonValueKind.String ? action.GetString() : null;
}
