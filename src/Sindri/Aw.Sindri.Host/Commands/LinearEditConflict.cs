using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Context.Core.Sync;
using Aw.Kernel;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// The way on after 'linear edit' met a conflict (#6175): the verb prints Linear's own title or description as the 409 carries it (fenced for a session) and a code of exactly that text. The same edit with '--over &lt;code&gt;'
/// sends that text as the opened value, so it replaces what was shown and nothing newer: a change in Linear since has another code.
/// </summary>
internal static class LinearEditConflict
{
    /// <summary>The opened values for the second send.</summary>
    /// <param name="error">The route's refusal.</param>
    /// <param name="code">The code given with '--over'.</param>
    /// <param name="opened">The values of the first send, the stored copy's.</param>
    /// <returns>The values with Linear's text in place of each differing one, or null when the code isn't that of the text the refusal shows.</returns>
    public static IReadOnlyDictionary<string, JsonElement>? Confirmed(Error error, string code, IReadOnlyDictionary<string, JsonElement> opened)
    {
        var linear = Shown(error);
        if (linear.Count == 0 || Hidden(opened) || !string.Equals(Code(linear), code, StringComparison.Ordinal))
        {
            return null;
        }

        var values = new Dictionary<string, JsonElement>(opened, StringComparer.Ordinal);
        foreach (var (field, text) in linear)
        {
            values[field] = text;
        }

        return values;
    }

    /// <summary>The lines to print under a conflict.</summary>
    /// <param name="error">The route's refusal.</param>
    /// <param name="opened">The values that were sent as opened.</param>
    /// <returns>Linear's text and the way on, or null when the refusal shows no title or description.</returns>
    public static string? Help(Error error, IReadOnlyDictionary<string, JsonElement> opened)
    {
        var linear = Shown(error);
        if (linear.Count == 0)
        {
            return null;
        }

        if (Hidden(opened))
        {
            return "Sindri's copy has a redacted or withheld part, so this edit can't be sent from here (fix: edit it in Linear)";
        }

        var help = new StringBuilder();
        foreach (var (field, text) in linear)
        {
            _ = help.Append(field).Append(" in Linear now:\n").Append(Printable(text.GetString()!)).Append('\n');   // why: Shown keeps strings only
        }

        return help.Append("to put yours in its place, run the same edit again with --over ").Append(Code(linear)).Append(" (what yours leaves out is deleted in Linear)").ToString();
    }

    private static List<(string Field, JsonElement Text)> Shown(Error error)
    {
        var fields = error.Extensions?.FirstOrDefault(static m => string.Equals(m.Key, "fields", StringComparison.Ordinal)).Value;
        return fields is not { ValueKind: JsonValueKind.Array } list
            ? []
            : [.. list.EnumerateArray()
                .Select(static f => (Field: f.GetProperty("field").GetString()!, Text: f.GetProperty("linear")))   // why: the route names every field
                .Where(static f => f.Text.ValueKind == JsonValueKind.String && (string.Equals(f.Field, "title", StringComparison.Ordinal) || string.Equals(f.Field, "description", StringComparison.Ordinal)))];
    }

    // why: a secret or a withheld text was never shown, so the verb neither prints Linear's own nor replaces it
    private static bool Hidden(IReadOnlyDictionary<string, JsonElement> opened) =>
        opened.Values.Any(static v => v.GetString() is { } text && (text.Contains("[REDACTED:", StringComparison.Ordinal) || text.Contains(RecordBatches.WithheldComment, StringComparison.Ordinal)));

    private static string Code(List<(string Field, JsonElement Text)> linear) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\0', linear.Select(static f => f.Field + '\0' + f.Text.GetString())))))[..12];

    // why: Linear's own text may hold terminal control characters
    private static string Printable(string text) => new([.. text.Where(static c => c is '\n' or '\t' || !char.IsControl(c))]);
}
