using System.Text.Json;
using Aw.Kernel;
using Aw.Redaction;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Host.Commands;

/// <summary>What Linear has now of each field a project edit conflicted on, from the 409's body (#5492). A session's answer arrives already cleaned and fenced.</summary>
internal static class LinearProjectConflict
{
    /// <summary>One line for each field; a value with a secret in it is named and not printed.</summary>
    /// <param name="error">The route's refusal.</param>
    /// <returns>The lines; none when the refusal lists no field.</returns>
    public static IReadOnlyList<string> Lines(Error error)
    {
        var fields = error.Extensions?.FirstOrDefault(static m => string.Equals(m.Key, "fields", StringComparison.Ordinal)).Value;
        return fields is not { ValueKind: JsonValueKind.Array } list
            ? []
            : [.. list.EnumerateArray().Select(static f => $"{f.GetProperty("field").GetString()} in Linear now: {Shown(f.GetProperty("linear"))}")];
    }

    // why: every value! below is a string, the kind is checked first
    private static string Shown(JsonElement value) => value.ValueKind != JsonValueKind.String ? "nothing"
        : Redactor.Default.Scrub(value.GetString()!).Outcome != ScrubOutcome.Clean ? "a text with a secret in it (open Linear)"
        : SafeText.Escape(value.GetString()!);
}
